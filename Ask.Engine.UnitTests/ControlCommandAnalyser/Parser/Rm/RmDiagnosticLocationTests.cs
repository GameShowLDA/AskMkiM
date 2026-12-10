using Ask.Core.Services.Errors.Models;
using Ask.Engine.ControlCommandAnalyser;
using Ask.Engine.ControlCommandAnalyser.Model;
using Ask.Engine.ControlCommandAnalyser.Parser.Rm;
using Ask.Engine.ControlCommandAnalyser.RmTranslation.Translation;

namespace Ask.Engine.UnitTests.ControlCommandAnalyser.Parser.Rm;

public sealed class RmDiagnosticLocationTests
{
  [Theory]
  [InlineData("\r\n")]
  [InlineData("\n")]
  public void UnderliningUsesTheFullAddressOnTheActualSourceLine(string newline)
  {
    const string invalid = "1.6.[25,bad]";
    string source = string.Join(newline,
      "30 \u0420\u041c X102/1-32 =1.1.1-32",
      "     X1/1=1.6.1 // 1.6.[25,bad]",
      "",
      "     { 1.6.[25,bad] }",
      "  \t  K6/1-2   =" + invalid + " // comment",
      "      K7/1-2   =1.6.32-33");

    var (errors, diagnostics) = Analyze(source);
    var error = Assert.Single(errors);
    var diagnostic = Assert.Single(diagnostics);
    Assert.Equal(5, error.SourceLineNumber);
    Assert.Equal(5, diagnostic.LineNumber);
    Assert.Equal(source.LastIndexOf(invalid, StringComparison.Ordinal), diagnostic.Offset);
    Assert.Equal(invalid, source.Substring(diagnostic.Offset, diagnostic.Length));
  }

  [Fact]
  public void RepeatedInvalidAddressesInDifferentPartsAreUnderlinedSeparately()
  {
    const string invalid = "1.6.[25,bad]";
    const string first = "  * \u0427=1 K6/1-2=" + invalid;
    const string second = "    \u0427=2 /* spacer */ K7/1-2=" + invalid;
    string source = string.Join("\n", "30 \u0420\u041c", first, "*", second, "*");

    var (errors, diagnostics) = Analyze(source);
    Assert.Equal(new[] { 2, 4 }, errors.Select(error => error.SourceLineNumber));
    Assert.Collection(diagnostics,
      firstDiagnostic => Assert.Equal(source.IndexOf(invalid, StringComparison.Ordinal), firstDiagnostic.Offset),
      secondDiagnostic => Assert.Equal(source.LastIndexOf(invalid, StringComparison.Ordinal), secondDiagnostic.Offset));
    Assert.All(diagnostics, diagnostic => Assert.Equal(invalid, source.Substring(diagnostic.Offset, diagnostic.Length)));
  }

  [Fact]
  public void RepeatedInvalidAddressesOnOneLineDoNotCollapseOntoTheFirstOccurrence()
  {
    const string invalid = "1.6.[25,bad]";
    const string source = "30 \u0420\u041c K6/1-2=" + invalid + " \"spacer\" K7/1-2=" + invalid;

    var (errors, diagnostics) = Analyze(source);
    Assert.Equal(2, errors.Length);
    Assert.Equal(new[] { source.IndexOf(invalid, StringComparison.Ordinal),
      source.LastIndexOf(invalid, StringComparison.Ordinal) }, diagnostics.Select(diagnostic => diagnostic.Offset));
  }

  [Fact]
  public void LiveAnalysisKeepsTheAddressErrorSeparateFromTheAutoVshWarning()
  {
    const string invalid = "1.6.[25,bad]";
    const string source = "30 \u0420\u041c X1/1=1.6.1\r\n K6/1-2=" + invalid;
    var manager = CreateManager();

    var diagnostics = manager.AnalyzeSource(source);

    var error = Assert.Single(diagnostics, diagnostic => diagnostic.Code == ErrorCode.Rm_CannotParseExpression.ToString());
    Assert.False(error.IsWarning);
    Assert.Equal(2, error.LineNumber);
    Assert.Equal(invalid, source.Substring(error.Offset, error.Length));
    var warning = Assert.Single(diagnostics, diagnostic => diagnostic.Code == WarningCode.Gen_VshCommandAddedAutomatically.ToString());
    Assert.True(warning.IsWarning);
    Assert.NotNull(warning.Suggestion);
  }

  private static CommandTranslationManager CreateManager() =>
    new(new[] { new RmCommandParser(() => Array.Empty<LegacyRelaySwitchModuleInfo>()) });

  [Fact]
  public void LiveTablePreservesSourceIssuesAndMatchesUnderlining()
  {
    const string source = "30 РМ X1/1=1.6.1\r\n K6/1-2=1.6.[25,bad]";
    var manager = CreateManager();
    var issues = manager.AnalyzeSourceIssues(source);
    var diagnostics = manager.AnalyzeSource(source);
    Assert.Contains(issues, issue => issue is ErrorItem { Code: ErrorCode.Rm_CannotParseExpression, SourceLineNumber: 2 });
    Assert.Contains(issues, issue => issue is WarningItem { Code: WarningCode.Gen_VshCommandAddedAutomatically });
    foreach (var diagnostic in diagnostics)
      Assert.Contains(issues, issue => issue.CodeString == diagnostic.Code
        && issue.Description == diagnostic.Description && issue.IsWarning == diagnostic.IsWarning);
    Assert.Empty(manager.AnalyzeSourceIssues(string.Empty));
  }

  private static (ErrorItem[], SourceDiagnostic[]) Analyze(string source)
  {
    using var scope = CommandsModel.BeginAnalysisScope();
    var manager = CreateManager();
    var models = manager.ParseAll(source, emitMessages: false);
    var errors = Assert.Single(models).Errors.Where(error => error.Code == ErrorCode.Rm_CannotParseExpression).ToArray();
    var diagnostics = CommandTranslationManager.MapDiagnostics(source, models, CancellationToken.None)
      .Where(diagnostic => diagnostic.Code == ErrorCode.Rm_CannotParseExpression.ToString()).ToArray();
    return (errors, diagnostics);
  }
}
