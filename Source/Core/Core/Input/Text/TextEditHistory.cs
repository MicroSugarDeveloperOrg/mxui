using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Input;

internal readonly record struct TextEditSnapshot(string Text, int Anchor, int Caret, RichTextDocument? RichText = null);
internal enum TextEditKind { Transaction, Insert, Backspace, Delete }

/// <summary>Bounded history of committed text changes. Selection-only movement and IME
/// preview updates are deliberately not transactions.</summary>
internal sealed class TextEditHistory
{
    /// <summary>Maximum undo steps (oldest are dropped); 0 keeps none.</summary>
    public int Limit { get => _limit; set { _limit = Math.Max(0, value); while (_undo.Count > _limit) _undo.RemoveAt(0); } }
    /// <summary>When false, edits are not recorded and the history is cleared.</summary>
    public bool IsEnabled { get => _enabled; set { _enabled = value; if (!value) Clear(); } }
    private int _limit = 100;
    private bool _enabled = true;
    private readonly List<(TextEditSnapshot Before, TextEditSnapshot After)> _undo = new();
    private readonly List<(TextEditSnapshot Before, TextEditSnapshot After)> _redo = new();
    private TextEditKind _kind;
    private long _stamp;
    public void BreakGroup() => _kind = TextEditKind.Transaction;

    public bool CanUndo => _undo.Count != 0;
    public bool CanRedo => _redo.Count != 0;

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        BreakGroup();
    }

    public void Record(TextEditSnapshot before, TextEditSnapshot after, TextEditKind kind = TextEditKind.Transaction, double interval = 0)
    {
        if (!_enabled || _limit == 0) return;
        if (before.Text == after.Text && ReferenceEquals(before.RichText, after.RichText)) return;
        var stamp = MxuiApplication.Timestamp();
        var collapsed = before.Anchor == before.Caret && after.Anchor == after.Caret;
        if (interval > 0 && kind != TextEditKind.Transaction && kind == _kind && collapsed && _redo.Count == 0 && _undo.Count != 0 &&
            _undo[^1].After == before && (stamp - _stamp) * 1000d / System.Diagnostics.Stopwatch.Frequency <= interval)
        {
            _undo[^1] = (_undo[^1].Before, after); _stamp = stamp; return;
        }
        while (_undo.Count >= _limit) _undo.RemoveAt(0);
        _undo.Add((before, after));
        _redo.Clear();
        _kind = collapsed ? kind : TextEditKind.Transaction; _stamp = stamp;
    }

    public bool TryUndo(out TextEditSnapshot snapshot)
    {
        BreakGroup();
        if (_undo.Count == 0) { snapshot = default; return false; }
        var entry = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(entry);
        snapshot = entry.Before;
        return true;
    }

    public bool TryRedo(out TextEditSnapshot snapshot)
    {
        BreakGroup();
        if (_redo.Count == 0) { snapshot = default; return false; }
        var entry = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(entry);
        snapshot = entry.After;
        return true;
    }
}
