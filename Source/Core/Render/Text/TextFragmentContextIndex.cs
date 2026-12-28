using MicroSugar.Mxui.Rendering.UnicodeBidi;

namespace MicroSugar.Mxui.Rendering;

public readonly record struct TextFragmentContext(string Prefix, string Suffix, TextLayoutDirection Direction);
/// <summary>Preserves paragraph direction and explicit bidi state when a large paragraph is
/// shaped in bounded windows. No glyphs, advances, native layouts or drawing contexts are retained.</summary>
public sealed class TextFragmentContextIndex
{
    private static readonly char[] LineBreaks = { '\r', '\n' };
    private readonly TextFragmentContext[] _contexts;
    private readonly Dictionary<int, char> _fsi = new();
    public TextFragmentContext this[int index] => _contexts[index];
    private static int Strong(string text, int index)
    {
        var point = char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? char.ConvertToUtf32(text, index) : text[index];
        var type = (Directionality)(UnicodeClasses.BidiData(point) >> 24);
        return type == Directionality.L ? 0 : type is Directionality.R or Directionality.AL ? 1 : -1;
    }
    private static TextLayoutDirection Direction(string text, int first, int end)
    {
        var isolates = 0;
        for (var i = first; i < end; i++)
        {
            if (text[i] is >= '\u2066' and <= '\u2068') { isolates++; continue; }
            if (text[i] == '\u2069') { isolates = Math.Max(0, isolates - 1); continue; }
            if (isolates == 0 && Strong(text, i) is var direction && direction >= 0) return direction == 1 ? TextLayoutDirection.RightToLeft : TextLayoutDirection.LeftToRight;
        }
        return TextLayoutDirection.LeftToRight;
    }
    public TextFragmentContextIndex(string text, IReadOnlyList<(int Start, int Length)> windows)
    {
        _contexts = new TextFragmentContext[windows.Count];
        if (text.IndexOf('\u2068') >= 0)
        {
            var isolates = new List<(int Start, int Direction)>();
            void Close() { var item = isolates[isolates.Count - 1]; isolates.RemoveAt(isolates.Count - 1); if (text[item.Start] == '\u2068') _fsi[item.Start] = item.Direction == 1 ? '\u2067' : '\u2066'; }
            for (var i = 0; i < text.Length; i++)
            {
                var character = text[i];
                if (character is >= '\u2066' and <= '\u2068') { if (isolates.Count >= 4096) throw new ArgumentException("Bidi-control budget exceeded."); isolates.Add((i, -1)); }
                else if (character == '\u2069' && isolates.Count > 0) Close();
                else if (character is '\r' or '\n') { while (isolates.Count > 0) Close(); }
                else if (isolates.Count > 0 && isolates[isolates.Count - 1].Direction < 0 && Strong(text, i) is var strong && strong >= 0) isolates[isolates.Count - 1] = (isolates[isolates.Count - 1].Start, strong);
            }
            while (isolates.Count > 0) Close();
        }
        var controls = new List<char>(); var cursor = 0; var paragraphStart = -1; var paragraphEnd = -1; var prefix = ""; var controlVersion = -1;
        var direction = TextLayoutDirection.LeftToRight;
        for (var window = 0; window < windows.Count; window++)
        {
            var item = windows[window];
            if (item.Start < 0 || item.Length < 0 || item.Start > text.Length - item.Length || window > 0 && item.Start < windows[window - 1].Start) throw new ArgumentException("Windows must be ordered source ranges.");
            if (item.Start > paragraphEnd || paragraphStart < 0)
            {
                paragraphStart = item.Start; paragraphEnd = text.IndexOfAny(LineBreaks, paragraphStart); if (paragraphEnd < 0) paragraphEnd = text.Length;
                direction = Direction(text, paragraphStart, paragraphEnd); controls.Clear(); controlVersion = -1; cursor = paragraphStart;
            }
            for (; cursor < item.Start; cursor++)
            {
                if (text[cursor] is '\r' or '\n') { controls.Clear(); controlVersion = -1; }
                else if (TextBidiLevels.IsExplicitControl(text[cursor])) { if (controls.Count >= 4096) throw new ArgumentException("Bidi-control budget exceeded."); controls.Add(_fsi.TryGetValue(cursor, out var resolved) ? resolved : text[cursor]); }
            }
            if (controlVersion != controls.Count) { prefix = new string(controls.ToArray()); controlVersion = controls.Count; }
            var value = GetText(text, item.Start, item.Length);
            _contexts[window] = new(prefix, TextBidiLevels.CloseControls(prefix + value), direction);
        }
    }
    public string GetText(string source, int start, int length)
    {
        var result = source.Substring(start, length); if (_fsi.Count == 0 || result.IndexOf('\u2068') < 0) return result;
        var characters = result.ToCharArray(); for (var i = 0; i < characters.Length; i++) if (_fsi.TryGetValue(start + i, out var control)) characters[i] = control; return new(characters);
    }
}
