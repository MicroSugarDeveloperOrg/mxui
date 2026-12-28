using System.Text;

namespace MicroSugar.Mxui;

/// <summary>Shared CSV/TSV escaping for native/drawing consumers. No UI or reflection dependency.</summary>
public static class DelimitedText
{
    public static string Escape(string? value, char delimiter)
    {
        value ??= "";
        return value.IndexOfAny(new[] { delimiter, '"', '\r', '\n' }) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";
    }
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text, char delimiter = '\t', int maximumCells = 100000)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (delimiter is '\r' or '\n' or '"') throw new ArgumentOutOfRangeException(nameof(delimiter));
        if (maximumCells <= 0 || text.Length > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(maximumCells));
        var rows = new List<IReadOnlyList<string>>(); var row = new List<string>(); var field = new StringBuilder(); var quoted = false; var closed = false; var cells = 0;
        void Field() { if (++cells > maximumCells) throw new FormatException("The cell limit was exceeded."); row.Add(field.ToString()); field.Clear(); closed = false; }
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (quoted)
            {
                if (ch != '"') field.Append(ch);
                else if (i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else { quoted = false; closed = true; }
            }
            else if (ch == delimiter) Field();
            else if (ch is '\r' or '\n') { Field(); rows.Add(row.AsReadOnly()); row = new(); if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++; }
            else if (ch == '"' && field.Length == 0 && !closed) quoted = true;
            else { if (closed || ch == '"') throw new FormatException("Invalid quoted field."); field.Append(ch); }
        }
        if (quoted) throw new FormatException("Unterminated quoted field.");
        if (field.Length > 0 || row.Count > 0 || text.Length == 0 || text[text.Length - 1] is not ('\r' or '\n')) { Field(); rows.Add(row.AsReadOnly()); }
        return rows.AsReadOnly();
    }
}
