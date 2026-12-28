using System.Globalization;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// Caret movement over plain text shared by text editors: characters are user-perceived text elements (a surrogate
/// pair or base letter with combining marks moves as one), words follow the platform convention.
/// </summary>
public static class TextNavigation
{
    /// <summary>The start of the text element before <paramref name="index"/> (0 at the start).</summary>
    public static int PreviousCharacter(string text, int index)
    {
        index = Clamp(text, index);
        var previous = 0;
        foreach (var start in StringInfo.ParseCombiningCharacters(text)) { if (start >= index) break; previous = start; }
        return Math.Min(previous, index);
    }

    /// <summary>The end of the text element at <paramref name="index"/> (the text length at the end).</summary>
    public static int NextCharacter(string text, int index)
    {
        index = Clamp(text, index);
        foreach (var start in StringInfo.ParseCombiningCharacters(text)) if (start > index) return start;
        return text.Length;
    }

    /// <summary>The start of the word before <paramref name="index"/> (separators before it are skipped).</summary>
    public static int PreviousWord(string text, int index)
    {
        index = Clamp(text, index);
        while (index > 0 && !IsWord(text[index - 1])) index--;
        while (index > 0 && IsWord(text[index - 1])) index--;
        return index;
    }

    /// <summary>The next word boundary after <paramref name="index"/>: under <see cref="KeyboardConvention.Standard"/> the
    /// start of the next word (the current word and the separators after it are skipped); under
    /// <see cref="KeyboardConvention.Apple"/> the end of the current or next word.</summary>
    public static int NextWord(string text, int index, KeyboardConvention convention)
    {
        index = Clamp(text, index);
        if (convention == KeyboardConvention.Apple)
        {
            while (index < text.Length && !IsWord(text[index])) index++;
            while (index < text.Length && IsWord(text[index])) index++;
            return index;
        }
        while (index < text.Length && IsWord(text[index])) index++;
        while (index < text.Length && !IsWord(text[index])) index++;
        return index;
    }

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c) ||
        CharUnicodeInfo.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;
    private static int Clamp(string text, int index) => index < 0 ? 0 : index > text.Length ? text.Length : index;
}
