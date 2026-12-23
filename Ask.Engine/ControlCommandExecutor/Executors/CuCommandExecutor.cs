using Ask.Core.Services.Extensions;
using Ask.Core.Shared.DTO.Protocol;
using Ask.Core.Shared.Interfaces.UiInterfaces;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using Ask.Core.Shared.Metadata.Enums.UiEnums;
using Ask.Core.Shared.Metadata.Static.Messages;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandExecutor.Execution;
using Message;
using System.Windows;

namespace Ask.Engine.ControlCommandExecutor.Executors
{
  internal class CuCommandExecutor : CommandExecutorBase, ICommandExecutor
  {
    public string Mnemonic => EnumExtensions.GetCommandOrganizationalInfo(OrganizationalComands.CU).DisplayName;

    public async Task ExecuteAsync(CommandExecutionContext context, ProtocolModel protocolModel)
    {
      var command = GetRequiredCommand<CuCommandModel>(context);
      SetActiveLine(context, command);

      var nameCommand = $"{command.CommandNumber} {command.Mnemonic}";
      var sourceMessage = CommandMessages.FormatSourceLines(command.SourceLines);
      await CommandMessages.PublishCommandExecutionAsync(context.Console, nameCommand, sourceMessage, isBlockStart: false);
      AddDocumentedMessage(command, protocolModel);

      var isQuestion = command.CuType == CuCommandType.Question ||
                       command.MessageText.TrimEnd().EndsWith("?");

      if (!isQuestion)
      {
        // CommandExecutionState.LastCuResult = ShowInformation(command.MessageText);
        CommandExecutionState.LastRejectFlag = false;
        return;
      }

      var nextCommand = context.CommandExecutionManager.GetNextCommand(command);
      var hasConditionalJump = nextCommand is UpCommandModel;
      var questionResult = await ResolveQuestionAsync(
        context.Console, command.MessageText, hasConditionalJump);

      CommandExecutionState.LastCuResult = questionResult;
      CommandExecutionState.LastRejectFlag = questionResult == MessageBoxResult.No && hasConditionalJump;
    }

    internal static void AddDocumentedMessage(CuCommandModel command, ProtocolModel protocolModel)
    {
      ArgumentNullException.ThrowIfNull(command);
      ArgumentNullException.ThrowIfNull(protocolModel);

      if (!command.IsDocument || string.IsNullOrWhiteSpace(command.MessageText))
      {
        return;
      }

      var commandName = $"{command.CommandNumber} {command.Mnemonic}";
      protocolModel.AddInformation(commandName, CommandMessages.BuildControlInstructionDocumentMessage(command.MessageText));
    }

    private static MessageBoxResult ShowInformation(string message)
    {
      MessageBoxCustom.Show(message, "Информация", MessageBoxButton.OK, MessageBoxImage.Information);
      return MessageBoxResult.OK;
    }

    private static MessageBoxResult ShowQuestionDialog(string message)
    {
      return MessageBoxCustom.Show(
        $"{message}",
        "ПОДТВЕРДИТЬ?",
        MessageBoxButton.YesNo,
        MessageBoxImage.Question);
    }

    /// <summary>
    /// Повторно показывает текущий вопрос только после явного продолжения.
    /// Отрицательный ответ перед УП сохраняет штатный условный переход.
    /// </summary>
    internal static async Task<MessageBoxResult> ResolveQuestionAsync(
      IUserInteractionService userInteractionService,
      string message,
      bool hasConditionalJump,
      Func<string, MessageBoxResult>? showQuestion = null)
    {
      var token = userInteractionService.GetCancellationToken();
      showQuestion ??= ShowQuestionDialog;

      while (true)
      {
        token.ThrowIfCancellationRequested();
        var result = showQuestion(message);
        token.ThrowIfCancellationRequested();

        if (result == MessageBoxResult.Yes ||
            (result == MessageBoxResult.No && hasConditionalJump))
        {
          return result;
        }

        var action = await userInteractionService.WaitForCuResumeAsync();
        token.ThrowIfCancellationRequested();
        if (action != UserAction.Continue)
        {
          throw new OperationCanceledException("Выполнение остановлено оператором на команде ЦУ.", token);
        }

        // Явный пропуск/переход к другой команде обрабатывает существующая контрольная точка.
        await userInteractionService.WaitIfPausedAsync();
      }
    }
  }
}
