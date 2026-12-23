using Ask.Core.Services.FileFormats;
using Ask.Core.Shared.Metadata.Enums.FileEnums;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using System.Windows;
using System.Windows.Input;

namespace UI.Controls.TextEditorControl;

public partial class TextEditorUI
{
  private bool normalizeProgramInput;

  /// <summary>Включает нормализацию для исходной программы, в том числе новой ПК без имени файла.</summary>
  internal void EnableProgramTextNormalization() => normalizeProgramInput = true;

  private void InitializeProgramTextNormalization()
  {
    normalizeProgramInput = FileType is FileType.PK or FileType.PKW;
    textEditor.TextArea.TextEntering += OnProgramTextEntering;
    DataObject.AddPastingHandler(textEditor.TextArea, OnProgramPasting);
  }

  /// <summary>Загружает исходную ПК с заменой букв только в коде; исходный файл не перезаписывается.</summary>
  internal void LoadProgramText(string source)
  {
    Text = normalizeProgramInput && !IsReadOnly
      ? LookalikeLatinToCyrillicNormalizer.NormalizeProgram(source) : source;
  }

  /// <summary>Нормализует текущий исходник перед трансляцией, не меняя курсор или выделение.</summary>
  public string NormalizeProgramForTranslation()
  {
    var original = Text;
    var normalized = LookalikeLatinToCyrillicNormalizer.NormalizeProgram(original);
    if (!IsReadOnly && normalized != original)
    {
      using (textEditor.Document.RunUpdate())
        ReplaceChangedCharacters(textEditor.Document, original, normalized);
    }
    return normalized;
  }

  private void OnProgramTextEntering(object sender, TextCompositionEventArgs e)
  {
    if (!e.Handled && !string.IsNullOrEmpty(e.Text) && !e.Text.Any(char.IsControl) &&
        TryApplyNormalizedInput(e.Text, typing: true))
      e.Handled = true;
  }

  private void OnProgramPasting(object sender, DataObjectPastingEventArgs e)
  {
    if (e.DataObject.GetDataPresent(DataFormats.UnicodeText) &&
        e.DataObject.GetData(DataFormats.UnicodeText) is string input &&
        TryApplyNormalizedInput(input, typing: false))
      e.CancelCommand();
  }

  /// <summary>
  /// Вставляет нормализованный пользовательский ввод одной группой Undo.
  /// Незатронутые области документа и стандартный ввод остаются без изменений.
  /// </summary>
  internal bool TryApplyNormalizedInput(string input, bool typing)
  {
    if (!normalizeProgramInput || IsReadOnly || string.IsNullOrEmpty(input) ||
        textEditor.TextArea.Selection is RectangleSelection) return false;

    var document = textEditor.Document;
    var original = document.Text;
    int start = textEditor.SelectionStart;
    int count = textEditor.SelectionLength;
    var candidate = original.Remove(start, count).Insert(start, input);
    var normalized = LookalikeLatinToCyrillicNormalizer.NormalizeProgramEdit(
      candidate, start, start + input.Length, typing);
    if (normalized == candidate) return false;

    using (document.RunUpdate())
    {
      // Use AvalonEdit's own selection replacement, keeping caret and undo semantics.
      textEditor.TextArea.Selection.ReplaceSelectionWithText(input);
      // AvalonEdit may change line endings or the insertion position (e.g. virtual space).
      // Only apply the computed replacement when it describes the actual document.
      if (document.Text == candidate)
        ReplaceChangedCharacters(document, candidate, normalized);
      else
      {
        var actual = document.Text;
        int end = textEditor.CaretOffset;
        var prepared = LookalikeLatinToCyrillicNormalizer.NormalizeProgramEdit(
          actual, Math.Max(0, end - input.Length), end, typing);
        ReplaceChangedCharacters(document, actual, prepared);
      }
    }
    return true;
  }

  private static void ReplaceChangedCharacters(TextDocument document, string original, string normalized)
  {
    // Normalization is strictly length-preserving. CharacterReplace keeps anchors
    // (selection, caret, breakpoints) at their original offsets.
    for (int i = 0; i < original.Length;)
    {
      if (original[i] == normalized[i]) { i++; continue; }
      int start = i++;
      while (i < original.Length && original[i] != normalized[i]) i++;
      document.Replace(start, i - start, normalized.Substring(start, i - start),
        OffsetChangeMappingType.CharacterReplace);
    }
  }
}
