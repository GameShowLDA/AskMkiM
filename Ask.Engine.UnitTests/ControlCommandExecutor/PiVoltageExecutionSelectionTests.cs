using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Device.Runtime.Device;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Engine.ControlCommandExecutor.Executors;
using Moq;

namespace Ask.Engine.UnitTests.ControlCommandExecutor;

public sealed class PiVoltageExecutionSelectionTests
{
  private static PiCommandModel CreateCommand() => new()
  {
    CommandNumber = "70",
    VoltageType = VoltageEnum.Type.ACW,
    VoltageOptions = new(438, [372, 250, 100]),
    VoltageSource = "438В(372В, 250В, 100В)",
    TimeSource = "1С",
    SiCommand = new SiCommandModel { Voltage = 100 }
  };

  [Fact]
  public async Task UsesExplicitSelectionWithoutChangingTheTranslatedCommand()
  {
    var command = CreateCommand();
    var console = new Mock<IUserInteractionService>();
    int calls = 0;
    var manager = new CommandExecutionManager(console.Object, Mock.Of<ITextEditorAdapter>(), [command], null,
      selectPiVoltageAsync: (pi, _) =>
      {
        Assert.Same(command, pi);
        return Task.FromResult<double?>(++calls == 1 ? 372 : 250);
      });

    using var tester = new GPT79904();
    BreakdownInputValidator.ValidateCommand(tester, command);
    Assert.Equal(0, calls);

    var protocol = new ProtocolModel();
    var selected = await manager.ResolvePiVoltageAsync(command);
    Assert.Equal(372d, selected);
    PiCommandExecutor.AddCommandSummaryToProtocol(command, protocol, selected);
    var summary = Assert.Single(protocol.Info[$"70 {command.Mnemonic}"]);
    Assert.Contains("372В", summary.Message);
    Assert.DoesNotContain("438В", summary.Message);

    Assert.Equal(250d, await manager.ResolvePiVoltageAsync(command));
    Assert.Null(command.Voltage);
    Assert.Equal(100d, command.SiCommand.Voltage);
  }

  [Theory]
  [InlineData(null)]
  [InlineData(300d)]
  public async Task PiExecutorStopsBeforeDeviceAccessWhenChoiceIsCancelledOrNotListed(double? selection)
  {
    var command = CreateCommand();
    var console = new Mock<IUserInteractionService>();
    var editor = new Mock<ITextEditorAdapter>();
    var manager = new CommandExecutionManager(console.Object, editor.Object, [command], null,
      selectPiVoltageAsync: (_, _) => Task.FromResult(selection));
    var context = new CommandExecutionContext(manager, command, console.Object, editor.Object, "test.opk");
    var executor = new PiCommandExecutor();
    var protocol = new ProtocolModel();

    if (selection == null)
      await Assert.ThrowsAsync<OperationCanceledException>(() => executor.ExecuteAsync(context, protocol));
    else
      await Assert.ThrowsAsync<InputValidationException>(() => executor.ExecuteAsync(context, protocol));

    Assert.Empty(protocol.Info);
    editor.VerifyNoOtherCalls();
    Assert.Null(command.Voltage);
  }

  [Fact]
  public async Task SingleVoltageDoesNotAskAndMissingChoiceServiceDoesNotDefault()
  {
    var command = CreateCommand();
    var console = new Mock<IUserInteractionService>();
    var manager = new CommandExecutionManager(console.Object, Mock.Of<ITextEditorAdapter>(), [command], null);

    Assert.Equal(438d, await manager.ResolvePiVoltageAsync(new PiCommandModel { Voltage = 438 }));
    await Assert.ThrowsAsync<InputValidationException>(() => manager.ResolvePiVoltageAsync(command));
  }

  [Fact]
  public void RuntimePreflightRejectsAnOptionOutsideCurrentRange()
  {
    using var tester = new GPT79904();
    var command = CreateCommand();
    command.VoltageOptions = new(438, [372, 251]);
    Assert.Throws<InputValidationException>(() => BreakdownInputValidator.ValidateCommand(tester, command));
  }
}
