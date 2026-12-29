using Ask.Core.Services.Config.AppSettings;
using Ask.Core.Services.Errors.Device;
using Ask.Core.Services.UI;
using Ask.Core.Shared.Interfaces.DeviceInterfaces;
using Ask.Core.Shared.Interfaces.DeviceInterfaces.RelaySwitchModule;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.DeviceEnums;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.Device.Application.FunctionAdapters.ModuleRelayControl;
using Ask.Device.Runtime.Function.ModuleRelayControl;
using Ask.Engine.UnitTests.Services.Config;
using Moq;
using System.Text.Json;

namespace Ask.Engine.UnitTests.DeviceRuntime;

[Collection(nameof(ExecutionConfigCollection))]
public sealed class RelayPointResetStateTests
{
  [Theory]
  [InlineData("single")]
  [InlineData("verified")]
  [InlineData("range")]
  public async Task UnconfirmedDisconnectRetainsKnownPointsForSelectiveReset(string operation)
  {
    bool originalIdle = ExecutionConfig.GetIsIdleModeEnabled();
    try
    {
      ExecutionConfig.SetIdleMode(false);
      bool reject = false;
      var commands = new List<string>();
      var module = CreateModule((command, _, _) =>
      {
        commands.Add(command);
        return Task.FromResult(Response(reject ? "wrong-answer" : command));
      });
      var manager = new PointManager(module);
      Assert.True(await manager.ConnectRelayGroupAsync(BusPoint.A, 1, 2));
      Assert.True(await manager.ConnectRelayAsync(BusPoint.B, 1));
      reject = true;
      bool disconnected = await (operation switch
      {
        "single" => manager.DisconnectRelayAsync(BusPoint.A, 1),
        "verified" => manager.DisconnectRelayVerifiedAsync(BusPoint.A, 1),
        _ => manager.DisconnectRelayGroupAsync(BusPoint.A, 1, 2),
      });
      Assert.False(disconnected);
      Assert.Equal(new[] { 1, 2 }, manager.GetConnectedPoints().Where(point => point.Bus == BusPoint.A).Select(point => point.PointNumber));
      reject = false;
      commands.Clear();
      Assert.True(await manager.DisconnectingAllPointFromBusA());
      Assert.Equal(new[] { "8.1.1.2.", "8.2.1.2." }, commands);
      var remaining = Assert.Single(manager.GetConnectedPoints());
      Assert.Equal(BusPoint.B, remaining.Bus);
      Assert.Equal(1, remaining.PointNumber);
    }
    finally { ExecutionConfig.SetIdleMode(originalIdle); }
  }

  [Fact]
  public async Task SelectiveResetRetryAfterFalseAndNoResponseRetriesBothPoints()
  {
    bool originalIdle = ExecutionConfig.GetIsIdleModeEnabled();
    try
    {
      ExecutionConfig.SetIdleMode(false);
      int firstDisconnects = 0, secondDisconnects = 0;
      var module = CreateModule((command, timeout, device) =>
      {
        if (command == "8.1.1.2." && ++firstDisconnects <= 2)
          return Task.FromResult(Response("8.99.1.2."));
        if (command == "8.2.1.2." && ++secondDisconnects == 1)
          return Task.FromException<string>(new DeviceNoResponseException(device, command, timeout));
        return Task.FromResult(Response(command));
      });
      var manager = new PointManagerAdapter(module);
      var console = new Mock<IUserInteractionService>();
      console.SetupSequence(service => service.WaitUserActionAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()))
        .ReturnsAsync(UserAction.Retry).ReturnsAsync(UserAction.Abort);
      using var context = ControlProgramCommandExecutionContext.Enter();
      Assert.True(await manager.ConnectRelayGroupAsync(BusPoint.A, 1, 2));
      Assert.True(await manager.ConnectRelayAsync(BusPoint.B, 1));
      Assert.True(await manager.DisconnectingAllPointFromBusA(console.Object));
      Assert.Equal(3, firstDisconnects);
      Assert.Equal(2, secondDisconnects);
      console.Verify(service => service.WaitUserActionAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Once);
      var remaining = Assert.Single(manager.GetConnectedPoints());
      Assert.Equal(BusPoint.B, remaining.Bus);
      Assert.Equal(1, remaining.PointNumber);
    }
    finally { ExecutionConfig.SetIdleMode(originalIdle); }
  }

  private static IRelaySwitchModule CreateModule(Func<string, int, IRelaySwitchModule, Task<string>> respond)
  {
    var module = new Mock<IRelaySwitchModule>();
    module.SetupGet(device => device.Name).Returns("МКР (fake)");
    module.SetupGet(device => device.NumberChassis).Returns(2);
    module.SetupGet(device => device.Number).Returns(4);
    module.SetupGet(device => device.PointCount).Returns(100);
    module.SetupGet(device => device.ConnectableManager).Returns(new Mock<IConnectable>().Object);
    var protocol = new Mock<IDeviceProtocol>(MockBehavior.Strict);
    protocol.Setup(p => p.QueryAsync(It.IsAny<string>(), It.IsAny<double>(), It.IsAny<int>(),
      It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
      .Returns((string command, double _, int timeout, int _, int _, CancellationToken _) => respond(command, timeout, module.Object));
    module.SetupGet(device => device.DeviceProtocol).Returns(protocol.Object);
    return module.Object;
  }

  private static string Response(string answer) => JsonSerializer.Serialize(new
    { ModuleName = "MKR", NumberDevice = 4, NumberChassis = 2, Answer = answer.TrimEnd('.'), NotDefaultState = true, Checked = true });
}
