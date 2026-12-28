using System.Globalization;

namespace MicroSugar.Mxui.Input;

/// <summary>Platform-neutral, single-document editing state. Indices are UTF-16 offsets, with edits
/// and caret movement snapped to Unicode text elements rather than splitting surrogate/combining sequences.</summary>
public sealed class TextEditBuffer
{
    private string _text = string.Empty;
    private int _anchor, _caret;
    public string Text
    {
        get => _text;
        set
        {
            _text = value ?? throw new ArgumentNullException(nameof(value));
            _anchor = Snap(_text, Math.Min(_anchor, _text.Length), false);
            _caret = Snap(_text, Math.Min(_caret, _text.Length), false);
        }
    }
    /// <summary>Optional input mask: edits overwrite mask positions instead of inserting (the text keeps the mask length).</summary>
    public TextMask? Mask { get; set; }
    /// <summary>Maximum text length for edits (0 = unlimited); inserted text is cut to fit at a text element boundary.
    /// Assigning <see cref="Text"/> directly is not limited.</summary>
    public int MaxLength { get; set; }
    public int Caret => _caret;
    public TextSelection Selection => new(Math.Min(_anchor, _caret), Math.Abs(_anchor - _caret));

    internal TextEditSnapshot CaptureSnapshot() => new(_text, _anchor, _caret);

    internal void RestoreSnapshot(TextEditSnapshot snapshot)
    {
        _text = snapshot.Text;
        Select(snapshot.Anchor, snapshot.Caret);
    }

    public void Select(int anchor, int caret)
    {
        if (anchor < 0 || anchor > _text.Length) throw new ArgumentOutOfRangeException(nameof(anchor));
        if (caret < 0 || caret > _text.Length) throw new ArgumentOutOfRangeException(nameof(caret));
        _anchor = Snap(_text, anchor, false);
        _caret = Snap(_text, caret, false);
    }

    public void MoveLeft(bool extend = false)
    {
        if (!extend && Selection.Length != 0) { Select(Selection.Start, Selection.Start); return; }
        Move(PreviousBoundary(_text, _caret), extend);
    }
    public void MoveRight(bool extend = false)
    {
        if (!extend && Selection.Length != 0) { Select(Selection.End, Selection.End); return; }
        Move(NextBoundary(_text, _caret), extend);
    }
    public void MoveHome(bool extend = false) => Move(0, extend);
    public void MoveEnd(bool extend = false) => Move(_text.Length, extend);
    private void Move(int position, bool extend) => Select(extend ? _anchor : position, position);

    public bool ReplaceSelection(string replacement)
    {
        if (replacement is null) throw new ArgumentNullException(nameof(replacement));
        var selection = Selection;
        if (selection.Length == 0 && replacement.Length == 0) return false;
        if (Mask is { } mask)
        {
            var (masked, at) = mask.Replace(_text, selection.Start, selection.Length, replacement);
            if (masked == _text && at == _caret && selection.Length == 0) return false;
            _text = masked; _anchor = _caret = Math.Min(at, _text.Length);
            return true;
        }
        if (MaxLength > 0 && _text.Length - selection.Length + replacement.Length > MaxLength)
        {
            var room = Math.Max(0, MaxLength - (_text.Length - selection.Length));
            var cut = 0;
            foreach (var boundary in StringInfo.ParseCombiningCharacters(replacement)) { if (boundary > room) break; cut = boundary; }
            if (replacement.Length <= room) cut = replacement.Length;
            replacement = replacement.Substring(0, cut);
            if (selection.Length == 0 && replacement.Length == 0) return false;
        }
        _text = _text.Remove(selection.Start, selection.Length).Insert(selection.Start, replacement);
        _anchor = _caret = Snap(_text, selection.Start + replacement.Length, true);
        return true;
    }
    public bool DeleteBackward()
    {
        if (Mask is { } mask && Selection.Length == 0)
        {
            if (mask.DeleteBackward(_text, _caret) is not { } back) return false;
            _text = back.Text; _anchor = _caret = back.Caret; return true;
        }
        if (Selection.Length == 0)
        {
            if (_caret == 0) return false;
            Select(PreviousBoundary(_text, _caret), _caret);
        }
        return ReplaceSelection(string.Empty);
    }
    public bool DeleteForward()
    {
        if (Mask is { } mask && Selection.Length == 0)
        {
            if (mask.DeleteForward(_text, _caret) is not { } forward) return false;
            _text = forward.Text; _anchor = _caret = forward.Caret; return true;
        }
        if (Selection.Length == 0)
        {
            if (_caret == _text.Length) return false;
            Select(_caret, NextBoundary(_text, _caret));
        }
        return ReplaceSelection(string.Empty);
    }

    /// <summary>Delete text around the selection without deleting the selected text. Requests
    /// landing inside a grapheme are expanded to its boundary rather than splitting it.</summary>
    public bool DeleteSurrounding(int beforeLength, int afterLength, bool codePoints = false)
        => DeleteSurrounding(beforeLength, afterLength, codePoints, out _, out _);

    /// <summary>Also returns the two deleted ranges in the original document. They never
    /// include the selection, so callers can preserve independent composition spans.</summary>
    public bool DeleteSurrounding(int beforeLength, int afterLength, bool codePoints,
        out TextSelection beforeDeleted, out TextSelection afterDeleted)
    {
        if (beforeLength < 0) throw new ArgumentOutOfRangeException(nameof(beforeLength));
        if (afterLength < 0) throw new ArgumentOutOfRangeException(nameof(afterLength));
        var selection = Selection;
        var rawLeft = codePoints ? MoveCodePoints(selection.Start, beforeLength, false)
            : Math.Max(0, selection.Start - beforeLength);
        var rawRight = codePoints ? MoveCodePoints(selection.End, afterLength, true)
            : (int)Math.Min(_text.Length, (long)selection.End + afterLength);
        var left = Snap(_text, rawLeft, false);
        var right = Snap(_text, rawRight, true);
        beforeDeleted = new TextSelection(left, selection.Start - left);
        afterDeleted = new TextSelection(selection.End, right - selection.End);
        if (left == selection.Start && right == selection.End) return false;
        if (Mask is { } mask)
        {
            _text = mask.Replace(mask.Replace(_text, selection.End, right - selection.End, string.Empty).Text, left, selection.Start - left, string.Empty).Text;
            return true; // fixed-length text: the selection does not move
        }
        _text = _text.Remove(selection.End, right - selection.End)
            .Remove(left, selection.Start - left);
        var removedBefore = selection.Start - left;
        _anchor -= removedBefore;
        _caret -= removedBefore;
        return true;
    }

    private int MoveCodePoints(int position, int count, bool forward)
    {
        while (count-- > 0 && (forward ? position < _text.Length : position > 0))
        {
            if (forward)
            {
                var pair = char.IsHighSurrogate(_text[position]) && position + 1 < _text.Length &&
                    char.IsLowSurrogate(_text[position + 1]);
                position += pair ? 2 : 1;
            }
            else
            {
                var pair = position >= 2 && char.IsLowSurrogate(_text[position - 1]) &&
                    char.IsHighSurrogate(_text[position - 2]);
                position -= pair ? 2 : 1;
            }
        }
        return position;
    }

    private static int Snap(string text, int position, bool forward)
    {
        if (position == 0 || position == text.Length) return position;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, position);
        if (index >= 0) return position;
        index = ~index;
        return forward && index < starts.Length ? starts[index] : starts[index - 1];
    }
    private static int PreviousBoundary(string text, int position)
    {
        if (position <= 0) return 0;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, position);
        return starts[index >= 0 ? Math.Max(0, index - 1) : Math.Max(0, ~index - 1)];
    }
    private static int NextBoundary(string text, int position)
    {
        if (position >= text.Length) return text.Length;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, position);
        index = index >= 0 ? index + 1 : ~index;
        return index < starts.Length ? starts[index] : text.Length;
    }
}
