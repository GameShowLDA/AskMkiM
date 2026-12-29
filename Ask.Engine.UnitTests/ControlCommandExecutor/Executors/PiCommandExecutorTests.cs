using Ask.Core.Shared.DTO.Protocol;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Executors;

namespace Ask.Engine.UnitTests.ControlCommandExecutor.Executors;

public sealed class PiCommandExecutorTests
{
  [Theory]
  [InlineData("1с", 1d, "1с")]
  [InlineData("1500мс", 1.5d, "1.5с")]
  public void AddCommandSummaryToProtocol_AddsVoltageAndTimeWithoutDocumentationKey(string source, double time, string expected)
  {
    var command = new PiCommandModel
    {
      CommandNumber = "65",
      VoltageSource = "438В",
      TimeSource = source,
      Time = time,
    };
    var protocol = new ProtocolModel();

    PiCommandExecutor.AddCommandSummaryToProtocol(command, protocol);

    var message = Assert.Single(protocol.Info["65 ПИ"]);
    Assert.Equal($"Проверка прочности изоляции: 438В, {expected}", message.Message);
  }
}
