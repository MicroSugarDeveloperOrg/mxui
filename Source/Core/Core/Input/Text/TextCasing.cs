using System.Globalization;

namespace MicroSugar.Mxui
{
    /// <summary>Specifies how an editor converts newly committed user input.</summary>
    public enum CharacterCasing
    {
        /// <summary>Preserve the input.</summary>
        Normal,
        /// <summary>Convert to lowercase in the current culture.</summary>
        Lower,
        /// <summary>Convert to uppercase in the current culture.</summary>
        Upper
    }
}

namespace MicroSugar.Mxui.Input
{
    /// <summary>Optional casing policy for native and drawn text editors.</summary>
    public interface ITextInputCasing
    {
        /// <summary>Gets the conversion applied to committed input outside password fields.</summary>
        CharacterCasing CharacterCasing { get; }
    }

    internal static class TextCasing
    {
        // A shared prefix can belong to the replacement itself. Prefer the
        // original selection, then anchor the unchanged suffix at the new caret.
        internal static (int Start, string Value)? ConvertedEdit(string old, string text,
            (int Start, int Length) selection, int caret, CharacterCasing casing)
        {
            if (casing == CharacterCasing.Normal) return null;
            int tail = old.Length - selection.Start - selection.Length;
            if (selection.Length > 0 && selection.Start >= 0 && tail >= 0 && selection.Start <= text.Length - tail &&
                string.CompareOrdinal(old, 0, text, 0, selection.Start) == 0 &&
                string.CompareOrdinal(old, old.Length - tail, text, text.Length - tail, tail) == 0)
                return Change(selection.Start, text.Length - tail);

            if (old == text) return null;
            int end = caret;
            if ((uint)end > text.Length || text.Length - end > old.Length ||
                string.CompareOrdinal(old, old.Length - (text.Length - end), text, end, text.Length - end) != 0)
                end = text.Length;
            int oldEnd = old.Length - (text.Length - end);
            int start = 0;
            while (start < end && start < oldEnd && old[start] == text[start]) start++;
            while (end > start && oldEnd > start && old[oldEnd - 1] == text[end - 1]) { oldEnd--; end--; }
            return Change(start, end);

            (int Start, string Value)? Change(int from, int to)
            {
                if (from == to) return null;
                var raw = text.Substring(from, to - from);
                var converted = Convert(raw, casing);
                return converted == raw ? null : (from, converted);
            }
        }

        // An IME may mark existing text again. Only the changed span is user input.
        internal static string ConvertComposition(string original, string text, int caret, CharacterCasing casing)
        {
            if (original.Length == 0) return Convert(text, casing);
            if (ConvertedEdit(original, text, default, caret, casing) is not { } edit) return text;
            return text.Remove(edit.Start, edit.Value.Length).Insert(edit.Start, edit.Value);
        }

        // A char always occupies one UTF-16 code unit. Never shift selection offsets.
        internal static string Convert(string text, CharacterCasing casing)
        {
            if (casing == CharacterCasing.Normal || text.Length == 0) return text;
            var culture = CultureInfo.CurrentCulture;
            char[]? converted = null;
            for (int i = 0; i < text.Length; i++)
            {
                char c = casing == CharacterCasing.Upper ? char.ToUpper(text[i], culture) : char.ToLower(text[i], culture);
                if (c != text[i]) (converted ??= text.ToCharArray())[i] = c;
            }
            return converted is null ? text : new string(converted);
        }
    }
}
