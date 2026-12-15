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
    if (!string.IsNullOrWhiteSpace(item.ExpectationReason))
      rows.Add(new($"Что проверяется: {item.ExpectationReason}", null));
    if (item.ExpectedErrorLine is int errorLine)
    {
      string condition = $"Ошибка в строке {errorLine} (код не фиксирован)";
      var observed = diagnostics.FirstOrDefault(row => !row.Key.IsWarning && row.Key.LineNumber == errorLine);
      rows.Add(new(condition, observed.Text ?? (ran ? "Нет ошибки в этой строке" : ResultMessage(result)),
        !ran ? "Neutral" : observed.Key != null ? "Match" : "Missing"));
    }
    rows.Add(new(Heading("Диагностика", item.Expected?.Length), Heading("Диагностика", ran ? diagnostics.Length : null), "Heading"));
    if (ran && item.Expected != null)
      MatchDiagnostics(rows, item.Expected, diagnostics);
    else
      AppendUncompared(rows, item.Expected?.Select(d => FormatDiagnostic(d)), ran ? diagnostics.Select(d => d.Text) : null,
        "Диагностик нет", ResultMessage(result), item.ExpectedErrorLine != null ? "Коды не фиксированы" : "Эталон не задан");

    if (item.ExpectedRmPairs != null || result?.RmPairs != null)
    {
      rows.Add(new(Heading("Пары РМ", item.ExpectedRmPairs?.Length), Heading("Пары РМ", ran ? result!.RmPairs?.Count : null), "Heading"));
      if (ran && item.ExpectedRmPairs != null && result!.RmPairs is { } pairs)
        MatchPairs(rows, item.ExpectedRmPairs, pairs);
      else
        AppendUncompared(rows, item.ExpectedRmPairs?.Select(FormatPair), result?.RmPairs?.Select(FormatPair),
          "Пар нет", "Нет результата");
    }
    if (item.ExpectedSi != null || result?.Si != null)
    {
      rows.Add(new(Heading("Параметры СИ", item.ExpectedSi?.Length), Heading("Параметры СИ", ran ? result!.Si?.Count : null), "Heading"));
      if (ran && item.ExpectedSi != null && result!.Si is { } actual)
      {
        for (int i = 0; i < Math.Max(item.ExpectedSi.Length, actual.Count); i++)
        {
          var left = i < item.ExpectedSi.Length ? item.ExpectedSi[i] : null;
          var right = i < actual.Count ? actual[i] : null;
          if (left == null || right == null)
            rows.Add(new(left == null ? null : FormatSi(left), right == null ? null : FormatSi(right),
              left == null ? "Extra" : "Missing"));
          else
          {
            AddSiField(rows, "Напряжение", left.Voltage, right.Voltage, "В");
            AddSiField(rows, "Сопротивление", left.Resistance, right.Resistance, "МОм");
            AddSiField(rows, "Выдержка", left.Time, right.Time, "с");
            AddSiField(rows, "Ключи", left.Keys, right.Keys);
            AddSiField(rows, "Цепи", left.Scheme, right.Scheme);
          }
        }
        if (item.ExpectedSi.Length == 0 && actual.Count == 0) rows.Add(new("Команд нет", "Команд нет"));
      }
      else
        AppendUncompared(rows, item.ExpectedSi?.Select(FormatSi), ran ? result?.Si?.Select(FormatSi) : null,
          "Команд нет", "Нет результата");
    }
    if (item.ExpectedPi != null || result?.Pi != null)
    {
      rows.Add(new(Heading("Параметры ПИ", item.ExpectedPi?.Length), Heading("Параметры ПИ", ran ? result!.Pi?.Count : null), "Heading"));
      if (ran && item.ExpectedPi != null && result!.Pi is { } actual)
        MatchPi(rows, item.ExpectedPi, actual);
      else
        AppendUncompared(rows, item.ExpectedPi?.Select(FormatPi), ran ? result?.Pi?.Select(FormatPi) : null,
          "Команд нет", "Нет результата");
    }
    if (item.ExpectedBp != null || result?.Bp != null)
    {
      rows.Add(new(Heading("Переходы БП", item.ExpectedBp?.Length), Heading("Переходы БП", ran ? result!.Bp?.Count : null), "Heading"));
      if (ran && item.ExpectedBp != null && result!.Bp is { } actual)
      {
        for (int i = 0; i < Math.Max(item.ExpectedBp.Length, actual.Count); i++)
        {
          var left = i < item.ExpectedBp.Length ? item.ExpectedBp[i] : null;
          var right = i < actual.Count ? actual[i] : null;
          if (left == null || right == null)
            rows.Add(new(left == null ? null : FormatBp(left), right == null ? null : FormatBp(right),
              left == null ? "Extra" : "Missing"));
          else
            rows.Add(new(FormatBp(left), FormatBp(right), left == right ? "Match" : "Changed"));
        }
        if (item.ExpectedBp.Length == 0 && actual.Count == 0) rows.Add(new("Переходов нет", "Переходов нет"));
      }
      else
        AppendUncompared(rows, item.ExpectedBp?.Select(FormatBp), ran ? result?.Bp?.Select(FormatBp) : null,
          "Переходов нет", "Нет результата");
    }
    if (item.ExpectedUp != null || result?.Up != null)
    {
      rows.Add(new(Heading("Переходы УП", item.ExpectedUp?.Length), Heading("Переходы УП", ran ? result!.Up?.Count : null), "Heading"));
      if (ran && item.ExpectedUp != null && result!.Up is { } upActual)
      {
        for (int i = 0; i < Math.Max(item.ExpectedUp.Length, upActual.Count); i++)
        {
          var left = i < item.ExpectedUp.Length ? item.ExpectedUp[i] : null;
          var right = i < upActual.Count ? upActual[i] : null;
          if (left == null || right == null)
          {
            rows.Add(new(left == null ? null : FormatUp(left), right == null ? null : FormatUp(right),
              left == null ? "Extra" : "Missing"));
            continue;
          }
          rows.Add(new(FormatJump(left.Jump, "УП"), FormatJump(right.Jump, "УП"), left.Jump == right.Jump ? "Match" : "Changed"));
          if (left.ExecutionTarget != right.ExecutionTarget || left.Jump != left.ExecutionTarget || right.Jump != right.ExecutionTarget)
          {
            string Execution(TranslationJumpSnapshot? target) => target == null ? "При срабатывании: —" : $"При срабатывании: {FormatJump(target, "УП")}";
            if (left.ExecutionTarget != null || right.ExecutionTarget != null)
              rows.Add(new(Execution(left.ExecutionTarget), Execution(right.ExecutionTarget),
                left.ExecutionTarget == right.ExecutionTarget ? "Match" : "Changed"));
          }
        }
        if (item.ExpectedUp.Length == 0 && upActual.Count == 0) rows.Add(new("Переходов нет", "Переходов нет"));
      }
      else
        AppendUncompared(rows, item.ExpectedUp?.Select(FormatUp), ran ? result?.Up?.Select(FormatUp) : null,
          "Переходов нет", "Нет результата");
    }
    if (item.ExpectedText != null || result?.TextFields != null)
    {
      rows.Add(new("Поля команды", "Поля команды", "Heading"));
      if (ran && item.ExpectedText is { } expectedText && result!.TextFields is { } actualText)
      {
        // Keep rows aligned by command and field even when an optional field disappears.
        var pending = actualText.ToLookup(field => (field.CommandIndex, field.Field))
          .ToDictionary(group => group.Key, group => new Queue<TranslationTextField>(group));
        foreach (var left in expectedText)
        {
          if (pending.TryGetValue((left.CommandIndex, left.Field), out var fields) && fields.TryDequeue(out var right))
            rows.Add(new(FormatText(left), FormatText(right), left == right ? "Match" : "Changed"));
          else rows.Add(new(FormatText(left), null, "Missing"));
        }
        foreach (var right in pending.Values.SelectMany(fields => fields))
          rows.Add(new(null, FormatText(right), "Extra"));
        if (expectedText.Length == 0 && actualText.Count == 0) rows.Add(new("Команд нет", "Команд нет"));
      }
      else
        AppendUncompared(rows, item.ExpectedText?.Select(FormatText), ran ? result?.TextFields?.Select(FormatText) : null,
          "Команд нет", ResultMessage(result));
    }
    return rows;
  }

  private static string FormatText(TranslationTextField field) =>
    $"№{field.CommandIndex} · {field.Field}: {field.Value switch { null => "не указано", "" => "пусто", _ => field.Value }}";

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
    IEnumerable<string>? actual, string empty, string resultMessage, string noExpectation = "Эталон не задан")
  {
    var left = expected?.DefaultIfEmpty(empty) ?? [noExpectation];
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

  private static void MatchPi(List<TranslationComparisonRow> rows,
    IReadOnlyList<TranslationPiSnapshot> expected, IReadOnlyList<TranslationPiSnapshot> actual)
  {
    for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
    {
      var left = i < expected.Count ? expected[i] : null;
      var right = i < actual.Count ? actual[i] : null;
      if (left == null || right == null)
      {
        rows.Add(new(left == null ? null : FormatPi(left), right == null ? null : FormatPi(right),
          left == null ? "Extra" : "Missing"));
        continue;
      }
      rows.Add(new($"ПИ #{i + 1}: прочность", $"ПИ #{i + 1}: прочность", "Heading"));
      AddSiField(rows, "Режим", left.Mode, right.Mode);
      AddSiField(rows, "Испытательное напряжение", left.Voltage, right.Voltage, "В");
      if (left.Primary != null || right.Primary != null)
      {
        AddSiField(rows, "Основной вариант", left.Primary, right.Primary, "В");
        AddSiField(rows, "Альтернативы", left.Alternatives, right.Alternatives, "В");
      }
      AddSiField(rows, "Выдержка ПИ", left.Time, right.Time, "с");
      AddSiField(rows, "Ключи ПИ", left.Keys, right.Keys);
      AddSiField(rows, "Цепи", left.Scheme, right.Scheme);

      rows.Add(new("ПИ: стадия СИ", "ПИ: стадия СИ", "Heading"));
      if (left.Insulation is { } siLeft && right.Insulation is { } siRight)
      {
        AddSiField(rows, "Напряжение СИ", siLeft.Voltage, siRight.Voltage, "В");
        AddSiField(rows, "Сопротивление СИ", siLeft.Resistance, siRight.Resistance, "МОм");
        AddSiField(rows, "Выдержка СИ", siLeft.Time, siRight.Time, "с");
        AddSiField(rows, "Ключи СИ", siLeft.Keys, siRight.Keys);
        if (siLeft.Scheme != left.Scheme || siRight.Scheme != right.Scheme)
          AddSiField(rows, "Цепи СИ", siLeft.Scheme, siRight.Scheme);
      }
      else
        AddSiField(rows, "Модель СИ", left.Insulation, right.Insulation);
    }
    if (expected.Count == 0 && actual.Count == 0) rows.Add(new("Команд нет", "Команд нет"));
  }

  private static string FormatUp(TranslationUpSnapshot up) =>
    FormatJump(up.Jump, "УП") + (up.ExecutionTarget != null && up.ExecutionTarget != up.Jump
      ? $"\nПри срабатывании: {FormatJump(up.ExecutionTarget, "УП")}" : "");

  private static string FormatBp(TranslationJumpSnapshot bp) => FormatJump(bp, "БП");

  private static string FormatJump(TranslationJumpSnapshot bp, string mnemonic) =>
    $"{bp.Command} {mnemonic} → {(string.IsNullOrEmpty(bp.Operand) ? "—" : bp.Operand)}" +
    (bp.TargetLine is int line ? $", строка {line} ({bp.TargetMnemonic}, {(bp.Direction == "Backward" ? "назад" : bp.Direction == "Self" ? "на себя" : "вперёд")})"
      : bp.GeneratedTarget ? $" — автоматически добавленная {bp.TargetMnemonic}" : " — цель не разрешена");

  private static string FormatPi(TranslationPiSnapshot pi) =>
    $"{pi.Mode}; U={pi.Voltage}; варианты: {pi.Primary} ({pi.Alternatives}); t={pi.Time} с; ключи: {pi.Keys}; цепи: {pi.Scheme}" +
    (pi.Insulation == null ? "" : $"\nСИ: {FormatSi(pi.Insulation)}");

  private static void AddSiField<T>(List<TranslationComparisonRow> rows, string name, T left, T right, string? unit = null)
  {
    string Text(T value) => value is not null && value is not ""
      ? $"{name}: {value}{(unit == null ? "" : $" {unit}")}" : $"{name}: —";
    rows.Add(new(Text(left), Text(right), EqualityComparer<T>.Default.Equals(left, right) ? "Match" : "Changed"));
  }

  private static string FormatSi(TranslationSiSnapshot si) =>
    $"U={si.Voltage} В; R={si.Resistance} МОм; t={si.Time} с; ключи: {si.Keys}; цепи: {si.Scheme}";

  private static string FormatPair(TranslationRmPair pair) =>
    $"{(pair.PartNumber is int part ? $"Ч={part} · " : "")}{pair.OkPoint}" +
    $"{(pair.Synonym == null ? "" : $" == {pair.Synonym}")} → {pair.AskInput}";
}
