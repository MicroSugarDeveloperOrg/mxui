using System.Globalization;
using System.Text;

namespace MicroSugar.Mxui.Input;

/// <summary>
/// An input mask in the standard masked-text syntax: <c>0</c> digit (required), <c>9</c> digit or space,
/// <c>#</c> digit, space, + or -, <c>L</c> letter (required), <c>?</c> letter, <c>&amp;</c> any character (required),
/// <c>C</c> any character, <c>A</c> letter or digit (required), <c>a</c> letter or digit, <c>&lt;</c> / <c>&gt;</c> / <c>|</c>
/// lower / upper / no case conversion, <c>\</c> escapes the next character; <c>. , : / $</c> are the culture's
/// decimal, group, time, date and currency separators (when those are a single character); everything else is a literal.
/// The masked text always has one character per mask position (literals, entered characters, or the prompt), so
/// edits overwrite positions and never shift the text.
/// </summary>
public sealed class TextMask
{
    private enum CaseShift { None, Lower, Upper }
    private readonly struct Slot(char token, char literal, CaseShift shift, bool editable)
    {
        public char Token { get; } = token; public char Literal { get; } = literal;
        public CaseShift Shift { get; } = shift; public bool Editable { get; } = editable;
        public bool Required => Token is '0' or 'L' or '&' or 'A';
    }
    private readonly Slot[] _slots;

    public string Mask { get; }
    public char PromptChar { get; }
    /// <summary>Only ASCII characters are accepted.</summary>
    public bool AsciiOnly { get; }
    /// <summary>Entering the prompt character clears the position (otherwise it is ordinary input).</summary>
    public bool ResetOnPrompt { get; }
    /// <summary>Entering a space clears the position (otherwise it is ordinary input).</summary>
    public bool ResetOnSpace { get; }
    public int Length => _slots.Length;

    public TextMask(string mask, char promptChar = '_', CultureInfo? culture = null, bool asciiOnly = false, bool resetOnPrompt = true, bool resetOnSpace = true)
    {
        Mask = mask ?? throw new ArgumentNullException(nameof(mask));
        PromptChar = promptChar; AsciiOnly = asciiOnly; ResetOnPrompt = resetOnPrompt; ResetOnSpace = resetOnSpace;
        culture ??= CultureInfo.CurrentCulture;
        static char Single(string value, char fallback) => value.Length == 1 ? value[0] : fallback;
        var slots = new List<Slot>(); var shift = CaseShift.None;
        for (var i = 0; i < mask.Length; i++)
        {
            var c = mask[i];
            switch (c)
            {
                case '<': shift = CaseShift.Lower; continue;
                case '>': shift = CaseShift.Upper; continue;
                case '|': shift = CaseShift.None; continue;
                case '\\' when i + 1 < mask.Length: slots.Add(new Slot('\0', mask[++i], CaseShift.None, false)); continue;
                case '0' or '9' or '#' or 'L' or '?' or '&' or 'C' or 'A' or 'a': slots.Add(new Slot(c, '\0', shift, true)); continue;
                case '.': slots.Add(new Slot('\0', Single(culture.NumberFormat.NumberDecimalSeparator, '.'), CaseShift.None, false)); continue;
                case ',': slots.Add(new Slot('\0', Single(culture.NumberFormat.NumberGroupSeparator, ','), CaseShift.None, false)); continue;
                case ':': slots.Add(new Slot('\0', Single(culture.DateTimeFormat.TimeSeparator, ':'), CaseShift.None, false)); continue;
                case '/': slots.Add(new Slot('\0', Single(culture.DateTimeFormat.DateSeparator, '/'), CaseShift.None, false)); continue;
                case '$': slots.Add(new Slot('\0', Single(culture.NumberFormat.CurrencySymbol, '$'), CaseShift.None, false)); continue;
                default: slots.Add(new Slot('\0', c, CaseShift.None, false)); continue;
            }
        }
        _slots = slots.ToArray();
    }

    /// <summary>Masked text with unfilled positions shown as spaces (standard HidePromptOnLeave display); the length is kept.</summary>
    public string HidePrompts(string text)
    {
        if (!IsMasked(text)) return text;
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++) if (_slots[i].Editable && chars[i] == PromptChar) chars[i] = ' ';
        return new string(chars);
    }

    /// <summary>The mask with nothing entered (literals and prompts).</summary>
    public string Empty => new(_slots.Select(s => s.Editable ? PromptChar : s.Literal).ToArray());

    private bool Accepts(Slot slot, char c) => slot.Token switch
    {
        '0' => c is >= '0' and <= '9',
        '9' => c is >= '0' and <= '9' or ' ',
        '#' => c is >= '0' and <= '9' or ' ' or '+' or '-',
        'L' or '?' => char.IsLetter(c),
        '&' or 'C' => !char.IsControl(c),
        'A' or 'a' => char.IsLetterOrDigit(c),
        _ => false,
    };
    private static char Convert(Slot slot, char c) => slot.Shift switch
    { CaseShift.Lower => char.ToLowerInvariant(c), CaseShift.Upper => char.ToUpperInvariant(c), _ => c };

    private bool IsMasked(string text)
    {
        if (text.Length != _slots.Length) return false;
        for (var i = 0; i < text.Length; i++)
            if (_slots[i].Editable ? text[i] != PromptChar && (!Accepts(_slots[i], text[i]) || AsciiOnly && text[i] > 127) : text[i] != _slots[i].Literal) return false;
        return true;
    }

    /// <summary>Text already in masked form is kept (case-converted); anything else is entered character by character
    /// into an empty mask (literals in it are matched, rejected characters skipped).</summary>
    public string Format(string? value)
    {
        value ??= string.Empty;
        if (IsMasked(value))
        {
            var kept = value.ToCharArray();
            for (var i = 0; i < kept.Length; i++) if (_slots[i].Editable && kept[i] != PromptChar) kept[i] = Convert(_slots[i], kept[i]);
            return new string(kept);
        }
        var (text, _) = Replace(Empty, 0, 0, value);
        return text;
    }

    private int NextEditable(int from) { while (from < _slots.Length && !_slots[from].Editable) from++; return from; }
    private int SkipLiterals(int from) => NextEditable(from);

    /// <summary>Clears the selected positions and enters <paramref name="replacement"/> from its start.</summary>
    public (string Text, int Caret) Replace(string text, int start, int length, string replacement)
    {
        var chars = (IsMasked(text) ? text : Empty).ToCharArray();
        start = Math.Max(0, Math.Min(start, chars.Length)); length = Math.Max(0, Math.Min(length, chars.Length - start));
        for (var i = start; i < start + length; i++) if (_slots[i].Editable) chars[i] = PromptChar;
        var position = start;
        foreach (var c in replacement)
        {
            if (position >= chars.Length) break;
            if (!_slots[position].Editable && c == _slots[position].Literal) { position++; continue; }
            var slot = NextEditable(position);
            if (slot >= chars.Length) break;
            if (c == PromptChar && ResetOnPrompt || c == ' ' && ResetOnSpace) { chars[slot] = PromptChar; position = slot + 1; continue; }
            if (AsciiOnly && c > 127 || !Accepts(_slots[slot], c)) continue;
            chars[slot] = Convert(_slots[slot], c);
            position = slot + 1;
        }
        return (new string(chars), replacement.Length == 0 ? start : SkipLiterals(position));
    }

    /// <summary>Clears the editable position before <paramref name="caret"/>.</summary>
    public (string Text, int Caret)? DeleteBackward(string text, int caret)
    {
        var chars = (IsMasked(text) ? text : Empty).ToCharArray();
        var i = Math.Min(caret, chars.Length) - 1;
        while (i >= 0 && !_slots[i].Editable) i--;
        if (i < 0) return null;
        chars[i] = PromptChar;
        return (new string(chars), i);
    }

    /// <summary>Clears the editable position at or after <paramref name="caret"/>.</summary>
    public (string Text, int Caret)? DeleteForward(string text, int caret)
    {
        var chars = (IsMasked(text) ? text : Empty).ToCharArray();
        var i = NextEditable(Math.Max(0, caret));
        if (i >= chars.Length) return null;
        chars[i] = PromptChar;
        return (new string(chars), caret);
    }

    /// <summary>Every required position has a character.</summary>
    public bool IsCompleted(string text) => IsMasked(text) && _slots.Select((s, i) => !s.Required || text[i] != PromptChar).All(ok => ok);
    /// <summary>Every editable position has a character.</summary>
    public bool IsFull(string text) => IsMasked(text) && _slots.Select((s, i) => !s.Editable || text[i] != PromptChar).All(ok => ok);

    /// <summary>The entered characters only (no literals or prompts).</summary>
    public string Unmasked(string text)
    {
        if (!IsMasked(text)) return string.Empty;
        var builder = new StringBuilder();
        for (var i = 0; i < text.Length; i++) if (_slots[i].Editable && text[i] != PromptChar) builder.Append(text[i]);
        return builder.ToString();
    }
}
