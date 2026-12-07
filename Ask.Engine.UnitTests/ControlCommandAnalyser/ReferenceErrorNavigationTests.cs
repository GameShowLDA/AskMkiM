using Ask.Core.Services.Errors.Models;
using Ask.Core.Services.Translator;
using Ask.Core.Shared.DTO.Executor;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Model.Pr;
using Ask.Engine.ControlCommandAnalyser.Parser;
using Ask.Engine.ControlCommandAnalyser.Parser.Common.Helpers;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser;

public sealed class ReferenceErrorNavigationTests
{
  [Theory]
  [InlineData("50 СИ R>20МОм,100В,С *^40*", 1, "^40", false)]
  [InlineData("50 СИ R>20МОм,100В,С // ^40\r\n\r\n    * ^ 40 *", 3, "^ 40", false)]
  [InlineData("40 ПР R<10Ом *X1*\r\n50 СИ R>20МОм,100В,С\r\n\r\n    *^40*", 4, "^40", true)]
  public void ParseAll_InvalidReference_NavigatesToItsSource(string source, int line, string selected, bool targetHasError)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var manager = new CommandTranslationManager(new[] { new ReferenceSchemeParser() });

    var models = manager.ParseAll(source, emitMessages: false);
    var error = Assert.Single(models.Last().Errors, issue => issue.Code == ErrorCode.Gen_InvalidReference);
    Assert.Equal(targetHasError, error.Description.Contains("содержит ошибки", StringComparison.Ordinal));
    Assert.Equal("50 СИ", error.Command);
    Assert.Equal(line, error.SourceLineNumber);
    Assert.Equal("^40", error.SourceFragment);

    var sourceLine = source.Split("\r\n")[error.SourceLineNumber - 1];
    Assert.True(IssueSelectionHintResolver.TryResolve(error, sourceLine, out var hint));
    Assert.Equal(selected, sourceLine.Substring(hint.StartIndex, hint.Length));
  }

  private sealed class ReferenceSchemeParser : ICommandParser
  {
    public bool CanParse(MnemonicIdentifier mnemonic) => true;

    public BaseCommandModel Parse(string commandNumber, string mnemonic, int numberLine, List<string> lines)
    {
      if (commandNumber == "40")
      {
        var target = new PrCommandModel
        {
          CommandNumber = commandNumber,
          StartLineNumber = numberLine,
          PointsSourse = "*X1*",
          SourceLines = new List<string>(lines),
        };
        target.Errors.Add(new ErrorItem { Description = "Test target error" });
        return target;
      }

      var current = new SiCommandModel
      {
        CommandNumber = commandNumber,
        StartLineNumber = numberLine,
        SourceLines = new List<string>(lines),
      };
      var rm = new RmCommandModel { PointsMap = new Dictionary<string, string> { ["X1"] = "1.1.1" } };
      string body = string.Concat(lines);
      string remainder = body[body.IndexOf('*')..];
      current.Scheme = SchemeManager.GetScheme(current, rm, numberLine, ref remainder);
      return current;
    }
  }
}
