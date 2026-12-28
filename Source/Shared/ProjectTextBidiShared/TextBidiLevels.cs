using MicroSugar.Mxui.Rendering.UnicodeBidi;
using MicroSugar.Mxui.Rendering.UnicodeBidi.Utils;

namespace MicroSugar.Mxui.Rendering;

// Only direction/embedding levels. Advances and grapheme boxes must come from
// the backend's retained native drawing layout, never from this resolver.
internal sealed class TextBidiLevels
{
    private readonly string _text;
    private string? _nativeText;
    internal sbyte BaseLevel { get; }
    internal sbyte[] Levels { get; }
    internal TextBidiLevels(string text, TextLayoutDirection direction)
    {
        _text = text;
        // Most retained UI labels are printable ASCII in an LTR paragraph.
        // UAX #9 resolves all their levels to zero; avoid allocating processor buffers.
        var ascii = direction != TextLayoutDirection.RightToLeft;
        for (var i = 0; ascii && i < text.Length; i++) ascii = text[i] >= 0x20 && text[i] <= 0x7e;
        if (ascii) { BaseLevel = 0; Levels = new sbyte[text.Length]; return; }
        var points = new List<int>(); var offsets = new List<int>();
        for (var i = 0; i < text.Length;)
        {
            offsets.Add(i);
            var pair = char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]);
            points.Add(pair ? char.ConvertToUtf32(text, i) : text[i]); i += pair ? 2 : 1;
        }
        var requested = direction switch { TextLayoutDirection.LeftToRight => (sbyte)0,
            TextLayoutDirection.RightToLeft => (sbyte)1, _ => (sbyte)2 };
        var data = new BidiData(); data.Init(new Slice<int>(points.ToArray()), requested);
        var bidi = new Bidi(); bidi.Process(data);
        BaseLevel = (sbyte)bidi.ResolvedParagraphEmbeddingLevel;
        Levels = new sbyte[text.Length];
        for (var i = 0; i < offsets.Count; i++)
            for (var j = offsets[i]; j < (i + 1 < offsets.Count ? offsets[i + 1] : text.Length); j++)
                Levels[j] = bidi.ResolvedLevels[i];
    }
    // Replay only explicit controls before a soft break, never preceding visible
    // characters. Convert FSI from its whole isolate, including later lines.
    internal string NativeText
    {
        get
        {
            if (_nativeText is not null) return _nativeText;
            if (!_text.Contains('\u2068')) return _nativeText = _text;
            var chars = _text.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (chars[i] != '\u2068') continue;
                var depth = 0; var end = i + 1;
                for (; end < chars.Length; end++)
                {
                    if (chars[end] is '\u2066' or '\u2067' or '\u2068') depth++;
                    else if (chars[end] == '\u2069') { if (depth == 0) break; depth--; }
                }
                var direction = new TextBidiLevels(_text.Substring(i + 1, end - i - 1), TextLayoutDirection.Auto);
                chars[i] = direction.BaseLevel == 0 ? '\u2066' : '\u2067';
            }
            return _nativeText = new string(chars);
        }
    }
    internal static bool IsExplicitControl(char value)
        => value is >= '\u202a' and <= '\u202e' or >= '\u2066' and <= '\u2069';
    internal string Prefix(int start)
        => start == 0 ? string.Empty : new string(NativeText.Take(start).Where(IsExplicitControl).ToArray());
    internal static string CloseControls(string text)
    {
        var stack = new List<char>();
        foreach (var value in text)
        {
            if (value is '\u202a' or '\u202b' or '\u202d' or '\u202e' or '\u2066' or '\u2067' or '\u2068') stack.Add(value);
            else if (value == '\u202c' && stack.Count > 0 && stack[stack.Count - 1] < '\u2066') stack.RemoveAt(stack.Count - 1);
            else if (value == '\u2069')
            {
                var isolate = stack.FindLastIndex(c => c >= '\u2066');
                if (isolate >= 0) stack.RemoveRange(isolate, stack.Count - isolate);
            }
        }
        return new string(stack.AsEnumerable().Reverse().Select(c => c >= '\u2066' ? '\u2069' : '\u202c').ToArray());
    }
    internal sbyte[] LineLevels(int start, int length)
    {
        if (start < 0 || length < 0 || start > _text.Length - length) throw new ArgumentOutOfRangeException(nameof(start));
        var levels = Levels.AsSpan(start, length).ToArray();
        // UAX #9 L1 uses original character types at the soft break.
        static Directionality Type(string value, int index)
        {
            if (char.IsLowSurrogate(value[index]) && index > 0 && char.IsHighSurrogate(value[index - 1])) index--;
            var point = char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1])
                ? char.ConvertToUtf32(value, index) : value[index];
            return (Directionality)(UnicodeClasses.BidiData(point) >> 24);
        }
        static bool Resettable(Directionality type) => type is Directionality.WS or Directionality.BN
            or Directionality.LRE or Directionality.RLE or Directionality.LRO or Directionality.RLO or Directionality.PDF
            or Directionality.LRI or Directionality.RLI or Directionality.FSI or Directionality.PDI;
        for (var i = 0; i < length; i++)
            if (Type(_text, start + i) is Directionality.S or Directionality.B)
            {
                levels[i] = BaseLevel;
                for (var j = i - 1; j >= 0 && Resettable(Type(_text, start + j)); j--) levels[j] = BaseLevel;
            }
        for (var i = length - 1; i >= 0 && Resettable(Type(_text, start + i)); i--) levels[i] = BaseLevel;
        return levels;
    }

}
