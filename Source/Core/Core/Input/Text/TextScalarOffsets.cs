namespace MicroSugar.Mxui.Input;

/// <summary>Maps Unicode scalar offsets used by ATK to Core's UTF-16 text offsets.
/// An unmatched surrogate occupies one scalar slot so malformed external text remains addressable.</summary>
public static class TextScalarOffsets
{
    public static int Count(string text)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        var count = 0;
        for (var i = 0; i < text.Length; i++, count++)
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
        return count;
    }

    public static int ToUtf16(string text, int scalarOffset)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (scalarOffset < 0) throw new ArgumentOutOfRangeException(nameof(scalarOffset));
        var i = 0;
        while (i < text.Length && scalarOffset-- > 0)
        {
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) i++;
            i++;
        }
        return i;
    }

    public static int FromUtf16(string text, int utf16Offset)
    {
        if (text is null) throw new ArgumentNullException(nameof(text));
        if (utf16Offset < 0 || utf16Offset > text.Length)
            throw new ArgumentOutOfRangeException(nameof(utf16Offset));
        var count = 0;
        for (var i = 0; i < utf16Offset; i++, count++)
            if (char.IsHighSurrogate(text[i]) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                if (i + 1 >= utf16Offset) break;
                i++;
            }
        return count;
    }
}
