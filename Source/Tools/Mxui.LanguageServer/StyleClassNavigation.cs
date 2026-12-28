using System.Text;

namespace MicroSugar.Mxui.LanguageServer;

/// <summary>Source ranges for the compiler's ASCII style class grammar, without interpreting declaration values.</summary>
internal static class StyleClassNavigation
{
    private static bool Start(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
    private static bool Part(char c) => Start(c) || c is >= '0' and <= '9' or '-';

    internal static IEnumerable<(string Name, int Start, int Length)> Values(string value, int offset)
    {
        var (text, map) = Decode(value);
        for (var i = 0; i < text.Length;)
        {
            if (char.IsWhiteSpace(text[i])) { i++; continue; }
            var start = i; while (i < text.Length && !char.IsWhiteSpace(text[i])) i++;
            if (Start(text[start]) && text[(start + 1)..i].All(Part))
                yield return Range(text, start, i, offset, map);
        }
    }

    internal static IEnumerable<(string Name, int Start, int Length)> Selector(string value, int start, int length,
        int offset = 0, bool xml = false)
    {
        var text = value; int[]? map = null;
        if (xml) { (text, map) = Decode(value); start = 0; length = text.Length; }
        var end = start + length; var brackets = 0;
        for (var i = start; i < end;)
        {
            if (text[i] == '/' && i + 1 < end && text[i + 1] == '*')
            {
                var close = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = close < 0 ? end : Math.Min(end, close + 2); continue;
            }
            if (text[i] is '\'' or '"')
            {
                var quote = text[i++];
                while (i < end) { var c = text[i++]; if (c == '\\' && i < end) i++; else if (c == quote) break; }
                continue;
            }
            if (text[i] == '[') brackets++;
            else if (text[i] == ']') brackets = Math.Max(0, brackets - 1);
            if (brackets == 0 && text[i] == '.' && i + 1 < end && Start(text[i + 1]))
            {
                var nameStart = ++i; while (i < end && Part(text[i])) i++;
                yield return Range(text, nameStart, i, offset, map); continue;
            }
            i++;
        }
    }

    private static (string Name, int Start, int Length) Range(string text, int start, int end, int offset, int[]? map) =>
        (text[start..end], offset + (map?[start] ?? start), (map?[end] ?? end) - (map?[start] ?? start));

    // XML entity spelling can change offsets: hot&#45;title must still select exactly its original source span.
    internal static (string Text, int[]? Map) Decode(string value)
    {
        if (!value.Contains('&')) return (value, null);
        var text = new StringBuilder(value.Length); var map = new List<int>(value.Length + 1);
        for (var i = 0; i < value.Length;)
        {
            if (value[i] == '&')
            {
                var end = value.IndexOf(';', i, Math.Min(16, value.Length - i));
                if (end >= 0)
                {
                    var encoded = value[i..(end + 1)]; var decoded = System.Net.WebUtility.HtmlDecode(encoded);
                    if (decoded != encoded)
                    {
                        foreach (var c in decoded) { map.Add(i); text.Append(c); }
                        i = end + 1; continue;
                    }
                }
            }
            map.Add(i); text.Append(value[i++]);
        }
        map.Add(value.Length); return (text.ToString(), map.ToArray());
    }
}
