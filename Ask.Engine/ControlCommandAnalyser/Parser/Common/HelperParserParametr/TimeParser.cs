using System.Text.RegularExpressions;

namespace Ask.Engine.ControlCommandAnalyser.Parser.Common.HelperParserParametr
{
  /// <summary>
  /// Класс TimeParser.
  /// </summary>
  public class TimeParser
  {
    internal const string TokenPattern = @"(?<![^\s,;])(?<val>\d+(?:[.,]\d+)?)\s*(?<unit>(?:м[сc]|ms|с|c))\b";
    /// <summary>
    /// Парсит выражение времени вида "10мс", "200 ms", "5 с".
    /// </summary>
    /// <param name="input">Входная строка.</param>
    /// <returns>
    /// Кортеж: 
    /// - Value — числовое значение времени в виде строки (если найдено),
    /// - Unit — единица измерения времени (мс, ms, с, c),
    /// - Remainder — остаток строки после удаления выражения.
    /// </returns>
    public (string? Value, string? Unit, string Remainder) ParseTime(string input)
      => ParseTime(input, out _);

    /// <summary>Извлекает время и сохраняет исходную запись, не затрагивая параметры в скобках.</summary>
    internal (string? Value, string? Unit, string Remainder) ParseTime(string input, out string? source)
    {
      foreach (Match match in Regex.Matches(input, TokenPattern, RegexOptions.IgnoreCase))
      {
        var prefix = input[..match.Index];
        if (prefix.Count(c => c == '(') > prefix.Count(c => c == ')'))
          continue;

        source = match.Value;
        return (match.Groups["val"].Value, match.Groups["unit"].Value.ToLowerInvariant(),
          input.Remove(match.Index, match.Length).Trim());
      }

      source = null;
      return (null, null, input);
    }
  }
}
