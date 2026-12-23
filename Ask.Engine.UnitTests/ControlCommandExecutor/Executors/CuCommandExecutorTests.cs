using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Interfaces.ExecutionInterfaces;
using Ask.Core.Shared.Exceptions;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Executors;
using Moq;
using System.Windows;

namespace Ask.Engine.UnitTests.ControlCommandExecutor.Executors;

public sealed class CuCommandExecutorTests
{
  [Fact]
  public void AddDocumentedMessage_WithDocumentationKey_AddsInstructionTextToProtocol()
  {
    var command = new CuCommandModel
    {
      CommandNumber = "40",
      IsDocument = true,
      MessageText = "Подключить изделие",
    };
    var protocol = new ProtocolModel();

    CuCommandExecutor.AddDocumentedMessage(command, protocol);

    var message = Assert.Single(protocol.Info["40 ЦУ"]);
    Assert.Equal("Подключить изделие", message.Message);
  }

  [Fact]
  public void AddDocumentedMessage_WithoutDocumentationKey_DoesNotChangeProtocol()
  {
    var command = new CuCommandModel
    {
      CommandNumber = "40",
      MessageText = "Подключить изделие",
    };
    var protocol = new ProtocolModel();

    CuCommandExecutor.AddDocumentedMessage(command, protocol);

    Assert.Empty(protocol.Info);
  }

  [Theory]
  [InlineData(MessageBoxResult.Yes, false)]
  [InlineData(MessageBoxResult.Yes, true)]
  [InlineData(MessageBoxResult.No, true)]
  public async Task AcceptedAnswerOrConditionalNo_DoesNotWait(MessageBoxResult answer, bool conditional)
  {
    var interaction = new Mock<IUserInteractionService>();
    var result = await CuCommandExecutor.ResolveQuestionAsync(interaction.Object, "Question?", conditional, _ => answer);
    Assert.Equal(answer, result);
    interaction.Verify(service => service.WaitForCuResumeAsync(), Times.Never);
  }

  [Theory]
  [InlineData(MessageBoxResult.No)]
  [InlineData(MessageBoxResult.None)]
  [InlineData(MessageBoxResult.Cancel)]
  public async Task ContinueAfterUnconfirmedAnswer_ShowsTheSameQuestionAgain(MessageBoxResult firstAnswer)
  {
    var interaction = new Mock<IUserInteractionService>();
    var firstResume = new TaskCompletionSource<UserAction>(TaskCreationOptions.RunContinuationsAsynchronously);
    var secondResume = new TaskCompletionSource<UserAction>(TaskCreationOptions.RunContinuationsAsynchronously);
    var secondWait = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var calls = new List<string>();
    interaction.SetupSequence(service => service.WaitForCuResumeAsync())
      .Returns(firstResume.Task)
      .Returns(async () => { secondWait.SetResult(); return await secondResume.Task; });
    var answers = new Queue<MessageBoxResult>(new[] { firstAnswer, MessageBoxResult.No, MessageBoxResult.Yes });
    var completion = CuCommandExecutor.ResolveQuestionAsync(interaction.Object, "Same question?", false,
      question => { calls.Add(question); return answers.Dequeue(); });
    Assert.Single(calls);
    Assert.False(completion.IsCompleted);

    firstResume.SetResult(UserAction.Continue);
    await secondWait.Task.WaitAsync(TimeSpan.FromSeconds(5));
    Assert.Equal(2, calls.Count);
    Assert.False(completion.IsCompleted);

    secondResume.SetResult(UserAction.Continue);
    Assert.Equal(MessageBoxResult.Yes, await completion.WaitAsync(TimeSpan.FromSeconds(5)));
    Assert.Equal(new[] { "Same question?", "Same question?", "Same question?" }, calls);
    interaction.Verify(service => service.WaitForCuResumeAsync(), Times.Exactly(2));
  }

  [Theory]
  [InlineData(UserAction.Abort)]
  [InlineData(UserAction.None)]
  [InlineData(UserAction.Retry)]
  public async Task NonContinueAction_DoesNotConfirmOrReopen(UserAction action)
  {
    var interaction = new Mock<IUserInteractionService>();
    interaction.Setup(service => service.WaitForCuResumeAsync()).ReturnsAsync(action);
    int questions = 0;
    await Assert.ThrowsAsync<OperationCanceledException>(() => CuCommandExecutor.ResolveQuestionAsync(
      interaction.Object, "Question?", false, _ => { questions++; return MessageBoxResult.No; }));
    Assert.Equal(1, questions);
  }

  [Fact]
  public async Task ExplicitCommandJump_UsesExistingCheckpointWithoutReopeningQuestion()
  {
    var interaction = new Mock<IUserInteractionService>();
    interaction.As<IExecutionPauseGate>().Setup(gate => gate.WaitIfPausedAsync(It.IsAny<CancellationToken>()))
      .ThrowsAsync(new CommandJumpRequestedException());
    interaction.Setup(service => service.WaitForCuResumeAsync()).ReturnsAsync(UserAction.Continue);
    int questions = 0;
    await Assert.ThrowsAsync<CommandJumpRequestedException>(() => CuCommandExecutor.ResolveQuestionAsync(
      interaction.Object, "Question?", false, _ => { questions++; return MessageBoxResult.No; }));
    Assert.Equal(1, questions);
  }

  [Fact]
  public async Task CancellationWhileWaiting_DoesNotReopenQuestion()
  {
    using var cancellation = new CancellationTokenSource();
    var interaction = new Mock<IUserInteractionService>();
    interaction.Setup(service => service.GetCancellationToken()).Returns(cancellation.Token);
    interaction.Setup(service => service.WaitForCuResumeAsync()).Returns(() =>
    {
      cancellation.Cancel();
      return Task.FromResult(UserAction.Continue);
    });
    int questions = 0;
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => CuCommandExecutor.ResolveQuestionAsync(
      interaction.Object, "Question?", false, _ => { questions++; return MessageBoxResult.No; }));
    Assert.Equal(1, questions);
  }
}
