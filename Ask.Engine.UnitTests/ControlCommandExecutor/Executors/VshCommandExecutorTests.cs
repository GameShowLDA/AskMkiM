using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Devices.RelaySwitchModule;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.SwitchingDevice;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule.Capabilities;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr;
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
    public Mock<IConnectable> Connectable { get; } = new();
    public HashSet<SwitchingBus> Connected { get; } = [];
    public List<(bool Connect, SwitchingBus Bus)> Writes { get; } = [];
    private readonly int rack;
    public FakeModule(int chassis, int number, SwitchingBusNew supported, int rack = 0)
    {
      this.rack = rack;
      Device.SetupGet(x => x.NumberChassis).Returns(chassis);
      Device.SetupGet(x => x.Number).Returns(number);
      Device.SetupProperty(x => x.BusType, supported);
      Device.SetupProperty(x => x.PointCount, 100);
      Device.SetupGet(x => x.BusManager).Returns(Bus.Object);
      Device.SetupGet(x => x.PointManager).Returns(Points.Object);
      Device.SetupGet(x => x.ConnectableManager).Returns(Connectable.Object);
      Connectable.Setup(x => x.InitializeAsync(It.IsAny<IUserInteractionService>())).ReturnsAsync((true, string.Empty));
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
      Points.Setup(x => x.ConnectRelayGroupAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
      Points.Setup(x => x.DisconnectRelayGroupAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
      Points.Setup(x => x.DisconnectingAllPoint(It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
      Points.Setup(x => x.DisconnectingAllPointFromBusA(It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
      Points.Setup(x => x.DisconnectingAllPointFromBusB(It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
    }
    public RelaySwitchModuleDto Dto() => new()
    {
      Number = Device.Object.Number, NumberChassis = Device.Object.NumberChassis, NumberRack = rack, BusType = Device.Object.BusType,
      PointCount = Device.Object.PointCount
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
  public async Task TranslatedProgramLoadsEveryUsedGroupMemberAndUsesOnlyPhysicalTargets()
  {
    var prior = new FakeModule(1, 4, SwitchingBusNew.AB1);
    var leader = new FakeModule(1, 6, SwitchingBusNew.AB1);
    var auxiliary = new FakeModule(1, 9, SwitchingBusNew.AB2);
    var unusedLeader = new FakeModule(1, 12, SwitchingBusNew.AB1);
    var unusedAux = new FakeModule(1, 15, SwitchingBusNew.AB2);
    var modules = new[] { prior, leader, auxiliary, unusedLeader, unusedAux };
    var configuration = modules.Select(module => module.Dto()).ToArray();
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(new BusInventory([1], [], configuration));
    var translation = analyzer.BuildTranslation(
      "10 ОК TEST\n30 РМ 1-6=1.6.1-6\n40 ВШ 4Ш\n50 ПТ *А2:1,3,4*В1:1*\n60 ОТ *А2:1,3,4*\n70 СК *В1*\n90 КЦ");
    Assert.All(translation.Models, model => Assert.Empty(model.Errors));
    var rm = Assert.Single(translation.Models.OfType<RmCommandModel>());
    var vsh = Assert.Single(translation.Models.OfType<VshCommandModel>());
    var pt = Assert.Single(translation.Models.OfType<PtCommandModel>());
    var ot = Assert.Single(translation.Models.OfType<OtCommandModel>());
    var ck = Assert.Single(translation.Models.OfType<CkCommandModel>());

    var switching = new Mock<ISwitchingDevice>();
    switching.SetupGet(device => device.NumberChassis).Returns(1);
    var switchConnect = new Mock<IConnectable>();
    switchConnect.Setup(manager => manager.InitializeAsync(It.IsAny<IUserInteractionService>())).ReturnsAsync((true, string.Empty));
    switchConnect.Setup(manager => manager.ResetAsync(It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
    switching.SetupGet(device => device.ConnectableManager).Returns(switchConnect.Object);
    var lookup = new EquipmentService.EquipmentLookup(
      _ => Task.FromResult(true),
      chassis => Task.FromResult<IReadOnlyList<IRelaySwitchModule>>(modules.Where(module => module.Device.Object.NumberChassis == chassis)
        .Select(module => module.Device.Object).ToArray()),
      _ => Task.FromResult<ISwitchingDevice?>(switching.Object));
    var consoleMock = ConsoleMock();
    var console = consoleMock.Object;
    var editor = new Mock<ITextEditorAdapter>().Object;
    var manager = new CommandExecutionManager(console, editor, translation.Models, null);
    var protocol = new ProtocolModel();
    CommandExecutionContext Context(Ask.Core.Shared.DTO.Executor.BaseCommandModel model) =>
      new(manager, model, console, editor, "");
    try
    {
      await new RmCommandExecutor(() => configuration, lookup).ExecuteAsync(Context(rm), protocol);
      Assert.Equal(new[] { 6, 9 }, EquipmentService.ValidRelayModules!.Select(module => module.Number).Order());
      Assert.Equal(6, rm.PointsMap.Count);
      Assert.All(rm.PointsMap.Values, value => Assert.StartsWith("1.6.", value));
      leader.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Once);
      auxiliary.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Once);
      foreach (var unused in new[] { prior, unusedLeader, unusedAux })
        unused.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Never);

      await new VshCommandExecutor(() => configuration).ExecuteAsync(Context(vsh), protocol);
      Assert.True(leader.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
      Assert.True(auxiliary.Connected.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
      leader.Writes.Clear();
      auxiliary.Writes.Clear();
      await new PtCommandExecutor().ExecuteAsync(Context(pt), protocol);
      await new OtCommandExecutor().ExecuteAsync(Context(ot), protocol);
      await new CkCommandExecutor().ExecuteAsync(Context(ck), protocol);
      var messages = consoleMock.Invocations.Where(invocation => invocation.Method.Name == nameof(IUserInteractionService.ShowMessageAsync))
        .Select(invocation => (ShowMessageModel)invocation.Arguments[0]).Select(message => message.Header).ToArray();
      Assert.Contains(messages, message => message != null && message.Contains("A2: 1 → 1.9.1") &&
        message.Contains("B1: 1 → 1.6.1"));
      Assert.Contains(messages, message => message != null && message.Contains("A2: 1 → 1.9.1") &&
        !message.Contains("B1: 1 → 1.6.1"));
      auxiliary.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>()), Times.Once);
      auxiliary.Points.Verify(p => p.ConnectRelayGroupAsync(BusPoint.A, 3, 4, It.IsAny<IUserInteractionService>()), Times.Once);
      auxiliary.Points.Verify(p => p.DisconnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>()), Times.Once);
      auxiliary.Points.Verify(p => p.DisconnectRelayGroupAsync(BusPoint.A, 3, 4, It.IsAny<IUserInteractionService>()), Times.Once);
      leader.Points.Verify(p => p.ConnectRelayAsync(BusPoint.B, 1, It.IsAny<IUserInteractionService>()), Times.Once);
      leader.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, It.IsAny<int>(), It.IsAny<IUserInteractionService>()), Times.Never);
      leader.Points.Verify(p => p.DisconnectingAllPointFromBusB(It.IsAny<IUserInteractionService>()), Times.Once);
      auxiliary.Points.Verify(p => p.DisconnectingAllPointFromBusB(It.IsAny<IUserInteractionService>()), Times.Never);
      Assert.Empty(leader.Writes);
      Assert.Empty(auxiliary.Writes);
      Assert.True(leader.Connected.SetEquals([SwitchingBus.A1, SwitchingBus.B1]));
      Assert.True(auxiliary.Connected.SetEquals([SwitchingBus.A2, SwitchingBus.B2]));
      Assert.All(new[] { prior, unusedLeader, unusedAux }, unused => Assert.Empty(unused.Writes));
    }
    finally { EquipmentService.ClearUsedDevices(); }
  }

  [Fact]
  public async Task RmLoadsCrossChassisAuxiliaryWithoutExpandingMeasurementChassisOrSwitchingLookup()
  {
    var leader = new FakeModule(1, 6, SwitchingBusNew.AB1, rack: 3);
    var auxiliary = new FakeModule(2, 9, SwitchingBusNew.AB2, rack: 3);
    var configuration = new[] { leader.Dto(), auxiliary.Dto() };
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(new BusInventory([1, 2], [3], configuration));
    var translation = analyzer.BuildTranslation("10 ОК TEST\n30 РМ 1-6=1.6.1-6\n40 ВШ 4Ш:3\n90 КЦ");
    Assert.All(translation.Models, model => Assert.Empty(model.Errors));
    var rm = Assert.Single(translation.Models.OfType<RmCommandModel>());
    var switching = new Mock<ISwitchingDevice>();
    var connect = new Mock<IConnectable>();
    connect.Setup(manager => manager.InitializeAsync(It.IsAny<IUserInteractionService>())).ReturnsAsync((true, string.Empty));
    connect.Setup(manager => manager.ResetAsync(It.IsAny<IUserInteractionService>())).ReturnsAsync(true);
    switching.SetupGet(device => device.ConnectableManager).Returns(connect.Object);
    var switchingLookups = new List<int>();
    var lookup = new EquipmentService.EquipmentLookup(_ => Task.FromResult(true),
      chassis => Task.FromResult<IReadOnlyList<IRelaySwitchModule>>(new[] { leader.Device.Object, auxiliary.Device.Object }
        .Where(module => module.NumberChassis == chassis).ToArray()),
      chassis => { switchingLookups.Add(chassis); return Task.FromResult<ISwitchingDevice?>(switching.Object); });
    var console = ConsoleMock().Object;
    var editor = new Mock<ITextEditorAdapter>().Object;
    var manager = new CommandExecutionManager(console, editor, translation.Models, null);
    try
    {
      await new RmCommandExecutor(() => configuration, lookup).ExecuteAsync(
        new CommandExecutionContext(manager, rm, console, editor, ""), new ProtocolModel());
      Assert.Equal(new[] { 1, 2 }, EquipmentService.ValidRelayModules!.Select(module => module.NumberChassis).Order());
      Assert.Equal(new[] { 1 }, EquipmentService.GetMeasurementChassisNumbers());
      Assert.Equal(new[] { 1 }, switchingLookups);
      auxiliary.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Once);
    }
    finally { EquipmentService.ClearUsedDevices(); }
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task RmRejectsMissingOrChangedRuntimeAuxiliaryBeforeInitialization(bool changedCapacity)
  {
    var leader = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var auxiliary = new FakeModule(1, 2, SwitchingBusNew.AB2);
    var configuration = new[] { leader.Dto(), auxiliary.Dto() };
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(new BusInventory([1], [], configuration));
    var translation = analyzer.BuildTranslation("10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n90 КЦ");
    Assert.All(translation.Models, model => Assert.Empty(model.Errors));
    var rm = Assert.Single(translation.Models.OfType<RmCommandModel>());
    var switching = new Mock<ISwitchingDevice>();
    var lookup = new EquipmentService.EquipmentLookup(_ => Task.FromResult(true),
      _ => Task.FromResult<IReadOnlyList<IRelaySwitchModule>>(changedCapacity
        ? new[] { leader.Device.Object, auxiliary.Device.Object } : new[] { leader.Device.Object }),
      _ => Task.FromResult<ISwitchingDevice?>(switching.Object));
    if (changedCapacity)
      auxiliary.Device.Object.PointCount = 2;
    var console = ConsoleMock().Object;
    var editor = new Mock<ITextEditorAdapter>().Object;
    var manager = new CommandExecutionManager(console, editor, translation.Models, null);
    try
    {
      await Assert.ThrowsAnyAsync<Exception>(() => new RmCommandExecutor(() => configuration, lookup).ExecuteAsync(
        new CommandExecutionContext(manager, rm, console, editor, ""), new ProtocolModel()));
      leader.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Never);
      auxiliary.Connectable.Verify(c => c.InitializeAsync(It.IsAny<IUserInteractionService>()), Times.Never);
      Assert.Empty(leader.Writes);
      Assert.Empty(auxiliary.Writes);
      Assert.Null(EquipmentService.ValidRelayModules);
    }
    finally { EquipmentService.ClearUsedDevices(); }
  }

  [Fact]
  public async Task SelectiveResetRejectsUnavailableBusBeforeResettingEarlierValidOne()
  {
    var first = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var second = new FakeModule(1, 2, SwitchingBusNew.AB2);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { first.Device.Object, second.Device.Object }]);
    try
    {
      var console = ConsoleMock().Object;
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus4);
      var ck = new CkCommandModel { CommandNumber = "50", SourceLines = ["50 СК *A1,B3*"],
        PointsSourse = "*A1,B3*", BusList = [SwitchingBus.A1, SwitchingBus.B3] };
      var manager = new CommandExecutionManager(console, editor, [vsh, ck], null);
      await manager.RelayBuses.ApplyAsync(vsh, [first.Device.Object, second.Device.Object], console, [first.Dto(), second.Dto()]);
      first.Writes.Clear();
      second.Writes.Clear();
      await Assert.ThrowsAsync<InvalidOperationException>(() => new CkCommandExecutor().ExecuteAsync(
        new CommandExecutionContext(manager, ck, console, editor, ""), new ProtocolModel()));
      first.Points.Verify(p => p.DisconnectingAllPointFromBusA(It.IsAny<IUserInteractionService>()), Times.Never);
      second.Points.Verify(p => p.DisconnectingAllPointFromBusB(It.IsAny<IUserInteractionService>()), Times.Never);
      Assert.Empty(first.Writes);
      Assert.Empty(second.Writes);
    }
    finally { setter.Invoke(null, [saved]); }
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task CancelledTimedCommandDoesNotPerformOppositePhase(bool connect)
  {
    var module = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { module.Device.Object }]);
    try
    {
      var console = ConsoleMock();
      console.As<IExecutionPauseGate>().Setup(gate => gate.DelayAsync(It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
        .ThrowsAsync(new OperationCanceledException());
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus2);
      var groups = new Dictionary<SwitchingBus, List<PointModel>> {
        [SwitchingBus.A1] = [new PointModel { DeviceNumber = 1, ModuleNumber = 1, PointNumber = 3 }] };
      BaseCommandModel command = connect
        ? new PtCommandModel { CommandNumber = "50", SourceLines = ["50 ПТ 10мс"], Time = .01, BusPointsDictionary = groups }
        : new OtCommandModel { CommandNumber = "50", SourceLines = ["50 ОТ 10мс"], Time = .01, TimeSource = "10мс", BusPointsDictionary = groups };
      var manager = new CommandExecutionManager(console.Object, editor, [vsh, command], null);
      await manager.RelayBuses.ApplyAsync(vsh, [module.Device.Object], console.Object, [module.Dto()]);
      ICommandExecutor executor = connect ? new PtCommandExecutor() : new OtCommandExecutor();
      await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.ExecuteAsync(
        new CommandExecutionContext(manager, command, console.Object, editor, ""), new ProtocolModel()));
      module.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 3, It.IsAny<IUserInteractionService>()), connect ? Times.Once() : Times.Never());
      module.Points.Verify(p => p.DisconnectRelayAsync(BusPoint.A, 3, It.IsAny<IUserInteractionService>()), connect ? Times.Never() : Times.Once());
    }
    finally { setter.Invoke(null, [saved]); }
  }

  [Fact]
  public async Task ExplicitPointCommandRejectsFalseRelayResult()
  {
    var module = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { module.Device.Object }]);
    try
    {
      module.Points.Setup(p => p.ConnectRelayAsync(BusPoint.A, 1, It.IsAny<IUserInteractionService>())).ReturnsAsync(false);
      var console = ConsoleMock().Object;
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus2);
      var pt = new PtCommandModel { CommandNumber = "50", SourceLines = ["50 ПТ"],
        BusPointsDictionary = new() {
          [SwitchingBus.A1] = [new PointModel { DeviceNumber = 1, ModuleNumber = 1, PointNumber = 1 },
            new PointModel { DeviceNumber = 1, ModuleNumber = 1, PointNumber = 3 }] } };
      var manager = new CommandExecutionManager(console, editor, [vsh, pt], null);
      await manager.RelayBuses.ApplyAsync(vsh, [module.Device.Object], console, [module.Dto()]);
      await Assert.ThrowsAsync<InvalidOperationException>(() => new PtCommandExecutor().ExecuteAsync(
        new CommandExecutionContext(manager, pt, console, editor, ""), new ProtocolModel()));
      module.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 3, It.IsAny<IUserInteractionService>()), Times.Never);
    }
    finally { setter.Invoke(null, [saved]); }
  }

  [Fact]
  public async Task TranslatedVshRejectsChangedPointCountBeforeBusWrites()
  {
    var first = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var second = new FakeModule(1, 2, SwitchingBusNew.AB2);
    var analyzer = CommandTranslationManager.CreateVshRegressionAnalyzer(
      new BusInventory([1], [], [first.Dto(), second.Dto()]));
    var vsh = Assert.Single(analyzer.BuildTranslation(
      "10 ОК TEST\n30 РМ 1-6=1.1.1-6\n40 ВШ 4Ш\n50 ПТ *А2:1,3,4*\n90 КЦ").Models.OfType<VshCommandModel>());
    Assert.Empty(vsh.Errors);
    second.Device.Object.PointCount = 2;
    var state = new RelayBusSelection();
    await Assert.ThrowsAsync<InvalidOperationException>(() => state.ApplyAsync(vsh,
      new[] { first.Device.Object, second.Device.Object }, ConsoleMock().Object, [first.Dto(), second.Dto()]));
    Assert.Empty(first.Writes);
    Assert.Empty(second.Writes);
    Assert.False(state.IsSelected);
  }

  [Fact]
  public async Task CommandsValidateAllPointNumbersBeforeTouchingAnyRelay()
  {
    var first = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var second = new FakeModule(1, 2, SwitchingBusNew.AB2);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { first.Device.Object, second.Device.Object }]);
    try
    {
      var console = ConsoleMock().Object;
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus4);
      var pt = new PtCommandModel { CommandNumber = "50", SourceLines = ["50 ПТ"],
        BusPointsDictionary = new() {
          [SwitchingBus.A1] = [new PointModel { DeviceNumber = 1, ModuleNumber = 1, PointNumber = 1 }],
          [SwitchingBus.A2] = [new PointModel { DeviceNumber = 1, ModuleNumber = 2, PointNumber = 101 }] } };
      var manager = new CommandExecutionManager(console, editor, [vsh, pt], null);
      await manager.RelayBuses.ApplyAsync(vsh, [first.Device.Object, second.Device.Object], console, [first.Dto(), second.Dto()]);
      first.Writes.Clear();
      second.Writes.Clear();
      await Assert.ThrowsAsync<InvalidOperationException>(() => new PtCommandExecutor().ExecuteAsync(
        new CommandExecutionContext(manager, pt, console, editor, ""), new ProtocolModel()));
      first.Points.Verify(p => p.ConnectRelayAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>()), Times.Never);
      second.Points.Verify(p => p.ConnectRelayAsync(It.IsAny<BusPoint>(), It.IsAny<int>(), It.IsAny<IUserInteractionService>()), Times.Never);
      Assert.Empty(first.Writes);
      Assert.Empty(second.Writes);
    }
    finally { setter.Invoke(null, [saved]); }
  }

  [Theory]
  [InlineData(0.2, "200мс", 200)]
  [InlineData(2, "2с", 2000)]
  public async Task TimedOtUsesNormalizedSecondsAndRestoresSamePhysicalPoint(double time, string source, int expectedMilliseconds)
  {
    var module = new FakeModule(1, 1, SwitchingBusNew.AB1);
    var property = typeof(EquipmentService).GetProperty(nameof(EquipmentService.ValidRelayModules))!;
    var setter = property.GetSetMethod(true)!;
    var saved = property.GetValue(null);
    setter.Invoke(null, [new List<IRelaySwitchModule> { module.Device.Object }]);
    try
    {
      var console = ConsoleMock();
      var editor = new Mock<ITextEditorAdapter>().Object;
      var vsh = Command(BusStructureEnum.Type.Bus2);
      var ot = new OtCommandModel { CommandNumber = "60", SourceLines = [$"60 ОТ {source}"],
        Time = time, TimeSource = source,
        BusPointsDictionary = new() { [SwitchingBus.A1] = [new PointModel { DeviceNumber = 1, ModuleNumber = 1, PointNumber = 3 }] } };
      var manager = new CommandExecutionManager(console.Object, editor, [vsh, ot], null);
      await manager.RelayBuses.ApplyAsync(vsh, [module.Device.Object], console.Object, [module.Dto()]);
      module.Writes.Clear();
      await new OtCommandExecutor().ExecuteAsync(new CommandExecutionContext(manager, ot, console.Object, editor, ""), new ProtocolModel());
      console.As<IExecutionPauseGate>().Verify(g => g.DelayAsync(TimeSpan.FromMilliseconds(expectedMilliseconds), CancellationToken.None), Times.Once);
      module.Points.Verify(p => p.DisconnectRelayAsync(BusPoint.A, 3, It.IsAny<IUserInteractionService>()), Times.Once);
      module.Points.Verify(p => p.ConnectRelayAsync(BusPoint.A, 3, It.IsAny<IUserInteractionService>()), Times.Once);
      Assert.Empty(module.Writes);
    }
    finally { setter.Invoke(null, [saved]); }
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
