using Ask.Core.Services.Errors.Models;
using Ask.Core.Shared.DTO.Executor;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;
using Ask.Engine.UnitTests.TestInfrastructure;
using Moq;

namespace Ask.Engine.UnitTests.ControlCommandExecutor;

public sealed class BpCommandExecutionTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public Task BpSkipsIntermediateCommandRegardlessOfRejectFlag(bool rejected) => WpfTestHost.RunAsync(async () =>
  {
    var jump = new BpCommandModel
    {
      CommandNumber = "125", TargetLabel = "310", FormattedStartLineNumber = 1,
      SourceLines = ["125 БП 310"],
    };
    var console = new Mock<IUserInteractionService>();
    var editor = new Mock<ITextEditorAdapter>();
    var visited = new List<int>();
    editor.Setup(x => x.SetActiveLine(It.IsAny<int>())).Callback<int>(line =>
    {
      visited.Add(line);
      if (line == 1)
        CommandExecutionState.LastRejectFlag = rejected;
    });
    var manager = new CommandExecutionManager(console.Object, editor.Object,
      [jump, Marker("80", 2), Marker("310", 3)], null);

    try
    {
      await manager.ExecuteAllAsync();
      Assert.Equal(new[] { 1, 3 }, visited.Distinct());
      console.Verify(x => x.CompleteCommandAsync(false), Times.Exactly(2));
      console.Verify(x => x.CompleteCommandAsync(true), Times.Never);
    }
    finally
    {
      CommandExecutionState.LastRejectFlag = false;
    }
  });

  [Fact]
  public Task BackwardJumpUsesTextOrderAndWaitsForCommandCompletion() => WpfTestHost.RunAsync(async () =>
  {
    var backwardReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var advance = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var console = new Mock<IUserInteractionService>();
    var editor = new Mock<ITextEditorAdapter>();
    var completed = 0;
    var visited = new List<int>();
    editor.Setup(x => x.SetActiveLine(It.IsAny<int>())).Callback<int>(line => visited.Add(line));
    console.Setup(x => x.CompleteCommandAsync(false)).Returns(() =>
    {
      if (++completed != 2)
        return Task.CompletedTask;

      backwardReached.TrySetResult();
      return advance.Task;
    });
    var manager = new CommandExecutionManager(console.Object, editor.Object,
      [Jump("10", "30", 1), Marker("900", 2), Jump("20", "310", 3),
       Jump("30", "900", 4), Marker("310", 5)], null);

    var execution = manager.ExecuteAllAsync();
    try
    {
      await backwardReached.Task.WaitAsync(TimeSpan.FromSeconds(5));
      Assert.Equal(new[] { 1, 4 }, visited.Distinct());
      Assert.False(execution.IsCompleted);
    }
    finally
    {
      advance.TrySetResult();
      await execution.WaitAsync(TimeSpan.FromSeconds(5));
    }

    Assert.Equal(new[] { 1, 4, 2, 3, 5 }, visited.Distinct());
    console.Verify(x => x.CompleteCommandAsync(false), Times.Exactly(5));
    console.Verify(x => x.CompleteCommandAsync(true), Times.Never);
  });

  [Theory]
  [InlineData("80", ErrorCode.Bp_TargetLabelNotFound)]
  [InlineData("125", ErrorCode.Bp_SelfReferenceJump)]
  [InlineData("", ErrorCode.Bp_InvalidTargetLabel)]
  public Task InvalidJumpIsRejectedBeforeAnyCommandRuns(string target, ErrorCode expected) => WpfTestHost.RunAsync(async () =>
  {
    var console = new Mock<IUserInteractionService>();
    var editor = new Mock<ITextEditorAdapter>();
    var manager = new CommandExecutionManager(console.Object, editor.Object,
      [Marker("10", 1), Jump("125", target, 2), Marker("080", 3)], null);

    var error = await Assert.ThrowsAsync<InputValidationException>(() => manager.ExecuteAllAsync());

    Assert.Equal(expected, error.Code);
    editor.Verify(x => x.SetActiveLine(It.IsAny<int>()), Times.Never);
    console.Verify(x => x.CompleteCommandAsync(It.IsAny<bool>()), Times.Never);
  });

  [Fact]
  public Task BackwardLoopCanBeCancelled() => WpfTestHost.RunAsync(async () =>
  {
    using var cancellation = new CancellationTokenSource();
    var console = new Mock<IUserInteractionService>();
    console.Setup(x => x.GetCancellationToken()).Returns(cancellation.Token);
    var completed = 0;
    console.Setup(x => x.CompleteCommandAsync(false)).Callback(() =>
    {
      if (++completed == 4)
        cancellation.Cancel();
      if (completed > 4)
        throw new InvalidOperationException("Execution ignored cancellation.");
    }).Returns(Task.CompletedTask);
    var manager = new CommandExecutionManager(console.Object, Mock.Of<ITextEditorAdapter>(),
      [Jump("10", "20", 1), Jump("20", "10", 2)], null);

    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => manager.ExecuteAllAsync());

    console.Verify(x => x.CompleteCommandAsync(false), Times.Exactly(4));
  });

  private static BpCommandModel Jump(string number, string target, int line) => new()
  {
    CommandNumber = number, TargetLabel = target, FormattedStartLineNumber = line,
    SourceLines = [$"{number} БП {target}"],
  };

  private static CpCommandModel Marker(string number, int line) => new()
  {
    CommandNumber = number, FormattedStartLineNumber = line, SourceLines = [$"{number} СП"],
  };
}
