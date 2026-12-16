using Ask.Engine.ControlCommandAnalyser;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace UI.Controls.TextEditorControl;

/// <summary>Adds space above command headers without inserting document characters.</summary>
internal sealed class CommandSpacingGenerator : VisualLineElementGenerator
{
  private HashSet<int> _headerLines = [];
  private int _halfLines;

  public void Update(TextDocument? document, int halfLines)
  {
    _halfLines = halfLines;
    _headerLines = document is not null && halfLines > 0
      ? CommandTranslationManager.FindCommandHeaderLines(document.Text).Skip(1).ToHashSet()
      : [];
  }

  public override int GetFirstInterestedOffset(int startOffset)
  {
    if (_headerLines.Count == 0)
      return -1;

    var line = CurrentContext.Document.GetLineByOffset(startOffset);
    return _headerLines.Contains(line.LineNumber + 1) ? line.EndOffset : -1;
  }

  public override VisualLineElement ConstructElement(int offset)
  {
    var view = CurrentContext.TextView;
    // Extend the previous line below its baseline so gutter markers stay aligned.
    double lineHeight = view.DefaultLineHeight;
    return new SpacingElement(lineHeight + lineHeight * _halfLines / 2, view.DefaultBaseline);
  }

  private sealed class SpacingElement(double height, double baseline) : VisualLineElement(1, 0)
  {
    public override bool HandlesLineBorders => true;

    public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
      => direction == LogicalDirection.Backward && visualColumn > VisualColumn ? VisualColumn : -1;

    public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
      => new SpacingRun(TextRunProperties, height, baseline);
  }

  private sealed class SpacingRun(TextRunProperties properties, double height, double baseline) : TextEmbeddedObject
  {
    public override CharacterBufferReference CharacterBufferReference => new(" ", 0);
    public override int Length => 1;
    public override TextRunProperties Properties => properties;
    public override LineBreakCondition BreakBefore => LineBreakCondition.BreakRestrained;
    public override LineBreakCondition BreakAfter => LineBreakCondition.BreakRestrained;
    public override bool HasFixedSize => true;
    public override TextEmbeddedObjectMetrics Format(double remainingParagraphWidth) => new(0, height, baseline);
    public override Rect ComputeBoundingBox(bool rightToLeft, bool sideways) => new(0, 0, 0, 0);
    public override void Draw(DrawingContext drawingContext, Point origin, bool rightToLeft, bool sideways) { }
  }
}
