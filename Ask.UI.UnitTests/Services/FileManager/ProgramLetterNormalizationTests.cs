using Ask.Core.Services.FileFormats;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using UI.Controls.TextEditorControl;
using UI.Services;
using System.Windows;
using ICSharpCode.AvalonEdit.Editing;

namespace Ask.UI.UnitTests.Services.FileManager;

public sealed class ProgramLetterNormalizationTests
{
  [Fact]
  public void CodeIsNormalizedButFreeTextCommentsAndIdentifiersArePreserved()
  {
    const string source =
      "10 OK TEST ABC\r\n20 СП ABC Company\r\n30 PM X1/1 = 1.6.1 // COMMENT ABC\r\n" +
      "   USB/2 = 1.6.2\r\n   { outer ABC /* nested ABC */ }\r\n" +
      "40 BШ 2Ш\r\n50 KC 20 Om *X1/1,USB/2* \"ABC COMMENT\"\r\n" +
      "60 ЦУ Д Press OK? \"ABC\"\r\n   TEST ABC\r\n90 КЦ";
    const string expected =
      "10 ОК TEST ABC\r\n20 СП ABC Company\r\n30 РМ Х1/1 = 1.6.1 // COMMENT ABC\r\n" +
      "   USB/2 = 1.6.2\r\n   { outer ABC /* nested ABC */ }\r\n" +
      "40 ВШ 2Ш\r\n50 КС 20 Ом *Х1/1,USB/2* \"ABC COMMENT\"\r\n" +
      "60 ЦУ Д Press OK? \"ABC\"\r\n   TEST ABC\r\n90 КЦ";
    var normalized = LookalikeLatinToCyrillicNormalizer.NormalizeProgram(source);
    Assert.Equal(expected, normalized);
    Assert.Equal(source.Length, normalized.Length);
    Assert.Equal(normalized, LookalikeLatinToCyrillicNormalizer.NormalizeProgram(normalized));
  }

  [Fact]
  public void MultiLineNestedCommentsAndTextRemainUnchanged()
  {
    const string source = "10 OK ABC\n{ 20 PM X1\n/* 30 BШ */\n}\n40 PM X2/1=1.1.1\n50 ЦУ \"Open ABC\n   ABC\n60 KC 1Om *X2/1*";
    const string expected = "10 ОК ABC\n{ 20 PM X1\n/* 30 BШ */\n}\n40 РМ Х2/1=1.1.1\n50 ЦУ \"Open ABC\n   ABC\n60 КС 1Ом *Х2/1*";
    Assert.Equal(expected, LookalikeLatinToCyrillicNormalizer.NormalizeProgram(source));
  }

  [Theory]
  [InlineData(FileType.PK)]
  [InlineData(FileType.PKW)]
  public void OpenSourceNormalizesEditorWithoutPersistingOriginal(FileType type) => RunInSta(() =>
  {
    const string original = "10 OK TEST ABC\r\n30 PM X1/1=1.6.1\r\n90 КЦ";
    var editor = new TextEditorUI(type);
    editor.LoadProgramText(original);
    Assert.Equal("10 ОК TEST ABC\r\n30 РМ Х1/1=1.6.1\r\n90 КЦ", editor.Text);
  });

  [Fact]
  public void TypingHeaderAndAddressUseSameUndoHistory() => RunInSta(() =>
  {
    var editor = new TextEditorUI(FileType.PKW);
    editor.Text = "30 ";
    editor.TextEditor.Document.UndoStack.ClearAll();
    editor.TextEditor.CaretOffset = editor.Text.Length;
    editor.TextArea.PerformTextInput("P");
    Assert.Equal("30 Р", editor.Text);
    Assert.Equal(4, editor.TextEditor.CaretOffset);
    editor.TextArea.PerformTextInput("M");
    Assert.Equal("30 РМ", editor.Text);
    editor.TextArea.PerformTextInput(" ");
    editor.TextArea.PerformTextInput("X");
    editor.TextArea.PerformTextInput("1");
    Assert.Equal("30 РМ Х1", editor.Text);
    editor.TextEditor.Document.UndoStack.Undo();
    Assert.Equal("30 РМ X", editor.Text);
    editor.TextEditor.Document.UndoStack.Redo();
    Assert.Equal("30 РМ Х1", editor.Text);
  });

  [Fact]
  public void PasteSelectionAndPreTranslationPreserveCaretAndUndo() => RunInSta(() =>
  {
    var editor = new TextEditorUI(FileType.PKW) { Text = "30 РМ START" };
    editor.TextEditor.Document.UndoStack.ClearAll();
    editor.Select(6, 5);
    var text = "X1/1=1.6.1";
    Assert.True(editor.TryApplyNormalizedInput(text, typing: false));
    Assert.Equal("30 РМ Х1/1=1.6.1", editor.Text);
    Assert.Equal(editor.Text.Length, editor.TextEditor.CaretOffset);
    editor.TextEditor.Document.UndoStack.Undo();
    Assert.Equal("30 РМ START", editor.Text);
    editor.TextEditor.Document.UndoStack.Redo();
    Assert.Equal("30 РМ Х1/1=1.6.1", editor.Text);

    editor.Text = "10 OK ABC\n30 PM X1/1=1.6.1";
    editor.Select(3, 2);
    editor.TextEditor.Document.UndoStack.ClearAll();
    var normalized = editor.NormalizeProgramForTranslation();
    Assert.Equal("10 ОК ABC\n30 РМ Х1/1=1.6.1", normalized);
    Assert.Equal(normalized, editor.Text);
    Assert.Equal(3, editor.TextEditor.SelectionStart);
    Assert.Equal(2, editor.TextEditor.SelectionLength);
    editor.TextEditor.Document.UndoStack.Undo();
    Assert.Equal("10 OK ABC\n30 PM X1/1=1.6.1", editor.Text);
  });

  [Fact]
  public void GenericEditorAndReadOnlyProtocolAreNotChanged() => RunInSta(() =>
  {
    var generic = new TextEditorUI();
    generic.LoadProgramText("10 OK ABC");
    Assert.Equal("10 OK ABC", generic.Text);
    var protocol = new TextEditorUI(FileType.Protocol);
    protocol.LoadProgramText("10 OK ABC");
    Assert.Equal("10 OK ABC", protocol.Text);
    Assert.False(protocol.TryApplyNormalizedInput("P", typing: true));
  });

  [Fact]
  public void TranslationInputNormalizerUsesSameRules()
  {
    const string source = "10 OK ABC\n30 PM X1/1=1.6.1\n90 КЦ";
    Assert.Equal("10 ОК ABC\r\n30 РМ Х1/1=1.6.1\r\n90 КЦ", TranslationInputNormalizer.Normalize(source));
  }

  private static void RunInSta(Action action)
  {
    Exception? error = null;
    var thread = new Thread(() => { try { action(); } catch (Exception ex) { error = ex; } }) { IsBackground = true };
    thread.SetApartmentState(ApartmentState.STA);
    thread.Start();
    Assert.True(thread.Join(TimeSpan.FromSeconds(20)));
    if (error != null) throw new InvalidOperationException("Ошибка теста редактора.", error);
  }
}
