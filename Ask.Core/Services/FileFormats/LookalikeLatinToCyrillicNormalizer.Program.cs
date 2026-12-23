using Ask.Core.Services.Extensions;
using Ask.Core.Shared.Metadata.Enums.TranslationEnums.Commands;
using System.Text.RegularExpressions;

namespace Ask.Core.Services.FileFormats;

public sealed partial class LookalikeLatinToCyrillicNormalizer
{
  private static readonly Regex ProgramHeader = new(@"^\s*\d+[ \t]+(?<mnemonic>[\p{L}_]+)", RegexOptions.Compiled);
  private static readonly Regex ProgramToken = new(@"[\p{L}\p{Nd}_$]+", RegexOptions.Compiled);
  private static readonly HashSet<string> ProgramMnemonics = Enum.GetValues<OrganizationalComands>()
    .Select(m => m.GetCommandOrganizationalInfo()?.DisplayName)
    .Concat(Enum.GetValues<MeasurementTypeCommand>().Select(m => m.GetCommandDisplayInfo()?.DisplayName))
    .OfType<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
  private static readonly HashSet<string> ProgramUnits = new(StringComparer.OrdinalIgnoreCase)
    { "Ом", "кОм", "МОм", "мОм", "мА", "мВ", "мс", "мкА", "мкВ", "мкФ", "нФ", "пФ", "кВ" };

  /// <summary>
  /// Нормализует только исходный код ПК, сохраняя длину текста, комментарии,
  /// текстовые поля, допустимые латинские идентификаторы и переносы строк.
  /// </summary>
  public static string NormalizeProgram(string? text) =>
    NormalizeProgramCore(text ?? string.Empty, null, null, false);

  /// <summary>
  /// Нормализует код в области пользовательского ввода после вставки текста.
  /// При наборе не преобразует незавершённый произвольный латинский идентификатор.
  /// </summary>
  public static string NormalizeProgramEdit(string text, int start, int end, bool typing)
    => NormalizeProgramCore(text, start, end, typing);

  private static string NormalizeProgramCore(string text, int? editStart, int? editEnd, bool typing)
  {
    if (text.Length == 0 || !text.Any(IsLatin)) return text;

    char[]? result = null;
    var comments = new Stack<char>();
    bool quoted = false;
    bool codeBody = false;
    int lineStart = 0;
    while (lineStart < text.Length)
    {
      int lineEnd = lineStart;
      while (lineEnd < text.Length && text[lineEnd] is not ('\r' or '\n')) lineEnd++;
      var line = text[lineStart..lineEnd];
      var mask = line.ToCharArray();

      // Determine text-command body for this physical line when not inside a comment.
      var rawHeader = comments.Count == 0 && !quoted ? ProgramHeader.Match(line) : null;
      bool freeText = rawHeader?.Success == true
        ? IsTextCommand(ConvertToken(rawHeader.Groups["mnemonic"].Value))
        : !codeBody;
      MaskProtected(mask, comments, ref quoted, freeText);
      var visible = new string(mask);
      var header = ProgramHeader.Match(visible);
      int bodyStart = 0;
      if (header.Success)
      {
        var token = header.Groups["mnemonic"];
        var normalized = ConvertToken(token.Value);
        // A prefix is accepted during typing so letters of a mnemonic are replaced immediately.
        if (ProgramMnemonics.Contains(normalized) ||
            (typing && ProgramMnemonics.Any(m => m.StartsWith(normalized, StringComparison.OrdinalIgnoreCase))))
          Change(token.Index, token.Value, normalized);
        bodyStart = token.Index + token.Length;
        codeBody = ProgramMnemonics.Contains(normalized) && !IsTextCommand(normalized);
      }

      if (codeBody)
      {
        foreach (Match token in ProgramToken.Matches(visible, bodyStart))
        {
          var value = token.Value;
          if (!value.Any(IsLatin) || value.Contains('$') || value.Contains('_')) continue;
          var normalized = ConvertToken(value);
          if (normalized == value || normalized.Any(IsLatin)) continue;
          // A pure alphabetic name can be a valid object identifier. Do not
          // partially convert it; only short keys, units and unambiguous code/address tokens.
          bool hasDigits = value.Any(char.IsDigit);
          bool mixed = value.Any(c => c is >= '\u0400' and <= '\u052F');
          bool knownUnit = ProgramUnits.Contains(normalized);
          if (!hasDigits && !mixed && !knownUnit && value.Length != 1) continue;
          if (typing && !hasDigits && !mixed && editEnd == lineStart + token.Index + token.Length)
            continue;
          Change(token.Index, value, normalized);
        }
      }

      void Change(int column, string original, string normalized)
      {
        if (original == normalized) return;
        int offset = lineStart + column;
        int end = offset + original.Length;
        if (editStart.HasValue && (offset > editEnd!.Value || end < editStart.Value)) return;
        result ??= text.ToCharArray();
        normalized.CopyTo(0, result, offset, normalized.Length);
      }

      lineStart = lineEnd;
      if (lineStart < text.Length && text[lineStart] == '\r') lineStart++;
      if (lineStart < text.Length && text[lineStart] == '\n') lineStart++;
    }
    return result is null ? text : new string(result);
  }

  private static bool IsTextCommand(string mnemonic) =>
    mnemonic.Equals("ОК", StringComparison.OrdinalIgnoreCase) ||
    mnemonic.Equals("СП", StringComparison.OrdinalIgnoreCase) ||
    mnemonic.Equals("ЦУ", StringComparison.OrdinalIgnoreCase);

  private static bool IsLatin(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

  private static string ConvertToken(string token)
  {
    // The existing conversion table remains the source of glyph mappings.
    // Lowercase b/h/t are equivalent under the case-insensitive control language.
    var chars = token.ToCharArray();
    for (int i = 0; i < chars.Length; i++)
    {
      if (chars[i] == '_' && i > 0) break; // Preserve defined suffixes such as _ACW.
      var c = chars[i];
      if (CharacterMap.TryGetValue(c, out var replacement))
        chars[i] = replacement;
      else if (c is 'b' or 'h' or 't' && CharacterMap.TryGetValue(char.ToUpperInvariant(c), out replacement))
        chars[i] = char.ToLowerInvariant(replacement);
    }
    return new string(chars);
  }

  /// <summary>Заменяет защищённые участки пробелами только для анализа, не в документе.</summary>
  private static void MaskProtected(char[] line, Stack<char> blocks, ref bool quoted, bool freeText)
  {
    for (int i = 0; i < line.Length; i++)
    {
      char c = line[i];
      char next = i + 1 < line.Length ? line[i + 1] : '\0';
      if (quoted)
      {
        line[i] = ' ';
        if (c == '"') quoted = false;
        continue;
      }
      if (c == '/' && next == '/')
      {
        Array.Fill(line, ' ', i, line.Length - i);
        break;
      }
      if (blocks.Count > 0)
      {
        line[i] = ' ';
        if (c == '/' && next == '*') { blocks.Push('/'); line[++i] = ' '; }
        else if (c == '{') blocks.Push('{');
        else if (c == '}' && blocks.Peek() == '{') blocks.Pop();
        else if (c == '*' && next == '/' && blocks.Peek() == '/') { blocks.Pop(); line[++i] = ' '; }
        continue;
      }
      if (c == '{') { blocks.Push('{'); line[i] = ' '; }
      else if (c == '/' && next == '*') { blocks.Push('/'); line[i] = line[++i] = ' '; }
      else if (c == '"') { quoted = true; line[i] = ' '; }
    }
    // An unmatched quote in a free-form message must not swallow the next command.
    if (freeText && blocks.Count == 0) quoted = false;
  }
}
