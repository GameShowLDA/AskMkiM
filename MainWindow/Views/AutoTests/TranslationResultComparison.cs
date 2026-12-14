using Ask.Engine.ControlCommandAnalyser.Testing;
using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;

namespace MainWindowProgram.Views.AutoTests;

internal sealed record TranslationComparisonRow(string? Expected, string? Actual, string Kind = "Neutral")
{
  public string ExpectedMarker => Kind is "Missing" or "Changed" ? "−" : Kind == "Match" ? "=" : "";
  public string ActualMarker => Kind is "Extra" or "Changed" ? "+" : "";
}

internal static class TranslationResultComparison
{
  public static IReadOnlyList<TranslationComparisonRow> Build(TranslationTestCase item, TranslationTestResult? result)
  {
    var rows = new List<TranslationComparisonRow>();
    bool ran = result is { Status: not TranslationTestStatus.Error };
    var diagnostics = result?.Diagnostics.Select(d => (
      Key: new TranslationExpectedDiagnostic(d.Code, d.LineNumber, d.IsWarning),
      Text: FormatDiagnostic(new(d.Code, d.LineNumber, d.IsWarning), d.Description))).ToArray() ?? [];
    rows.Add(new(Heading("Диагностика", item.Expected?.Length), Heading("Диагностика", ran ? diagnostics.Length : null), "Heading"));
    if (ran && item.Expected != null)
      MatchDiagnostics(rows, item.Expected, diagnostics);
    else
      AppendUncompared(rows, item.Expected?.Select(d => FormatDiagnostic(d)), ran ? diagnostics.Select(d => d.Text) : null,
        "Диагностик нет", ResultMessage(result));

    if (item.ExpectedRmPairs != null || result?.RmPairs != null)
    {
      rows.Add(new(Heading("Пары РМ", item.ExpectedRmPairs?.Length), Heading("Пары РМ", ran ? result!.RmPairs?.Count : null), "Heading"));
      if (ran && item.ExpectedRmPairs != null && result!.RmPairs is { } pairs)
        MatchPairs(rows, item.ExpectedRmPairs, pairs);
      else
        AppendUncompared(rows, item.ExpectedRmPairs?.Select(FormatPair), result?.RmPairs?.Select(FormatPair),
          "Пар нет", "Нет результата");
    }
    return rows;
  }

  private static void MatchDiagnostics(List<TranslationComparisonRow> rows,
    IReadOnlyList<TranslationExpectedDiagnostic> expected,
    IReadOnlyList<(TranslationExpectedDiagnostic Key, string Text)> actual)
  {
    // Diagnostics use an unordered multiset for pass/fail; descriptions are not part of the key.
    var available = actual.Select((d, i) => (d.Key, Index: i)).GroupBy(d => d.Key)
      .ToDictionary(group => group.Key, group => new Queue<int>(group.Select(d => d.Index)));
    var used = new bool[actual.Count];
    foreach (var diagnostic in expected)
    {
      if (available.TryGetValue(diagnostic, out var candidates) && candidates.TryDequeue(out var index))
      {
        used[index] = true;
        rows.Add(new(FormatDiagnostic(diagnostic), actual[index].Text, "Match"));
      }
      else
        rows.Add(new(FormatDiagnostic(diagnostic), null, "Missing"));
    }
    for (int i = 0; i < actual.Count; i++)
      if (!used[i]) rows.Add(new(null, actual[i].Text, "Extra"));
    if (expected.Count == 0 && actual.Count == 0) rows.Add(new("Диагностик нет", "Диагностик нет"));
  }

  private static void MatchPairs(List<TranslationComparisonRow> rows,
    IReadOnlyList<TranslationRmPair> expected, IReadOnlyList<TranslationRmPair> actual)
  {
    // The test checks pair order and all fields, including synonyms and part numbers.
    if (expected.Count == 0 || actual.Count == 0)
    {
      foreach (var pair in expected) rows.Add(new(FormatPair(pair), null, "Missing"));
      foreach (var pair in actual) rows.Add(new(null, FormatPair(pair), "Extra"));
      if (expected.Count == 0 && actual.Count == 0) rows.Add(new("Пар нет", "Пар нет"));
      return;
    }

    // Diff on identities, not on rendered strings (which might be ambiguous or multiline).
    var ids = new Dictionary<TranslationRmPair, int>();
    string Encode(TranslationRmPair pair)
    {
      if (!ids.TryGetValue(pair, out int id)) ids.Add(pair, id = ids.Count);
      return id.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    var diff = SideBySideDiffBuilder.Diff(Differ.Instance,
      string.Join("\n", expected.Select(Encode)), string.Join("\n", actual.Select(Encode)),
      ignoreWhiteSpace: false, ignoreCase: false);
    for (int i = 0; i < diff.OldText.Lines.Count; i++)
    {
      var oldLine = diff.OldText.Lines[i];
      var newLine = diff.NewText.Lines[i];
      string? left = oldLine.Position is int oldIndex ? FormatPair(expected[oldIndex - 1]) : null;
      string? right = newLine.Position is int newIndex ? FormatPair(actual[newIndex - 1]) : null;
      rows.Add(new(left, right, oldLine.Type == ChangeType.Unchanged ? "Match" :
        left == null ? "Extra" : right == null ? "Missing" : "Changed"));
    }
  }

  private static void AppendUncompared(List<TranslationComparisonRow> rows, IEnumerable<string>? expected,
    IEnumerable<string>? actual, string empty, string resultMessage)
  {
    var left = expected?.DefaultIfEmpty(empty) ?? ["Эталон не задан"];
    var right = actual?.DefaultIfEmpty(empty) ?? [resultMessage];
    using var expectedLines = left.GetEnumerator();
    using var actualLines = right.GetEnumerator();
    while (true)
    {
      bool hasExpected = expectedLines.MoveNext();
      bool hasActual = actualLines.MoveNext();
      if (!hasExpected && !hasActual) return;
      rows.Add(new(hasExpected ? expectedLines.Current : null, hasActual ? actualLines.Current : null));
    }
  }

  private static string ResultMessage(TranslationTestResult? result) => result == null
    ? "Сценарий ещё не запускался"
    : "Ошибка прогона: " + result.Error;

  private static string Heading(string name, int? count) => count is int value ? $"{name} ({value})" : name;

  private static string FormatDiagnostic(TranslationExpectedDiagnostic d, string? description = null) =>
    $"{(d.IsWarning ? "Предупреждение" : "Ошибка")}, строка {d.LineNumber}: {d.Code ?? "без кода"}" +
    (string.IsNullOrWhiteSpace(description) ? "" : $" — {description}");

  private static string FormatPair(TranslationRmPair pair) =>
    $"{(pair.PartNumber is int part ? $"Ч={part} · " : "")}{pair.OkPoint}" +
    $"{(pair.Synonym == null ? "" : $" == {pair.Synonym}")} → {pair.AskInput}";
}
