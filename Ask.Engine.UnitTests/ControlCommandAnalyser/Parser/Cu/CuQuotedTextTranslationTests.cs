using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Cp;
using Ask.Engine.ControlCommandAnalyser.Parser.Cu;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Cu;

public sealed class CuQuotedTextTranslationTests
{
  [Fact]
  public void Translation_PreservesQuotesInOperatorMessageButStillExtractsComments()
  {
    const string message = "При изменении \"не норма\" проверить сопротивление";
    const string comment = "{ комментарий для разработчика }";
    using var scope = CommandsModel.BeginAnalysisScope();
    var source = $"""
      10 ОК ТЕСТ.1175 * КАВЫЧКИ В ЦУ
      30 РМ C9/1 = 1.5.53
      80 ЦУ {message} {comment}
         Готово?
      310 КЦ
      """;

    var result = new CommandTranslationManager().BuildTranslation(source);
    var cu = Assert.Single(result.Models.OfType<CuCommandModel>());
    Assert.Empty(cu.Errors);
    Assert.Equal(CuCommandType.Question, cu.CuType);
    Assert.Equal(message + Environment.NewLine + "   Готово", cu.MessageText);
    Assert.Equal(comment, Assert.Single(cu.Comment));
    Assert.Contains("\tТекст сообщения:\n\t\t" + message, result.FormattedText);
  }

  [Theory]
  [InlineData("\"не норма\"")]
  [InlineData("Одиночная \" кавычка")]
  [InlineData("Статус \"проверить?\"")]
  public void ParseCu_PreservesQuotedText(string message)
  {
    var command = Assert.IsType<CuCommandModel>(
      new CuCommandParser().Parse("80", "ЦУ", 1, [$"80 ЦУ {message}"]));

    Assert.Equal(message, command.MessageText);
    Assert.Equal(CuCommandType.Information, command.CuType);
    Assert.Empty(command.Comment);
  }

  [Fact]
  public void ParseSp_StillTreatsQuotedTextAsComment()
  {
    var command = Assert.IsType<CpCommandModel>(
      new CpCommandParser().Parse("90", "СП", 1, ["90 СП Текст \"комментарий\""]));

    Assert.Equal("комментарий", Assert.Single(command.Comment));
  }
}
