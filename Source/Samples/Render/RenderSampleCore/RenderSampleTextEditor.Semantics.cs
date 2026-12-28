using System.Globalization;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.RenderSample;

// Optional host-facing capabilities, not additions to the minimal functional part.
public partial class RenderSampleTextEditor : IDrawingSemanticTextEditingRangeEditor, IDrawingSemanticTextEditingGeometryElement
{
    private DrawingSemanticTextGeometry? _geometry;
    public override DrawingSemanticRole SemanticRole => DrawingSemanticRole.TextBox;
    public override string? SemanticName => null;
    public override bool IsSemanticVisible => true;
    public override bool IsSemanticEnabled => !IsDisposed && IsInputEnabled;
    public override bool InvokeSemantic() => false;
    public override DrawingSemanticTextState SemanticTextState => new(Text, Selection, _buffer.Caret, IsReadOnly) { AcceptsReturn = AcceptsReturn };
    private bool CanSemanticEdit => !IsDisposed && IsVisible && IsInputEnabled && !IsReadOnly;
    public override bool SetSemanticText(string text)
    {
        if (text is null || !CanSemanticEdit || _preview.Length != 0 || Normalize(text) != text) return false;
        _buffer.Select(0, Text.Length); _buffer.ReplaceSelection(text); Publish(); return true;
    }
    public override bool SetSemanticSelection(int anchor, int caret)
    {
        if (IsDisposed || !IsVisible || !IsInputEnabled || _preview.Length != 0 ||
            anchor < 0 || caret < 0 || anchor > Text.Length || caret > Text.Length) return false;
        _buffer.Select(anchor, caret); ChangedGeometry(); return true;
    }
    public bool ReplaceSemanticTextRange(int start, int length, string replacement)
    {
        if (_preview.Length != 0) return false;
        return ReplaceSemanticEditingRange(start, length, replacement);
    }
    public bool ReplaceSemanticEditingRange(int start, int length, string replacement)
    {
        var text = DisplayText;
        if (!CanSemanticEdit || replacement is null || Normalize(replacement) != replacement ||
            start < 0 || length < 0 || start > text.Length - length) return false;
        var boundaries = StringInfo.ParseCombiningCharacters(text);
        bool Boundary(int offset) => offset == text.Length || Array.BinarySearch(boundaries, offset) >= 0;
        if (!Boundary(start) || !Boundary(start + length)) return false;
        _preview = ""; _buffer.Text = text;
        _buffer.Select(start, start + length); _buffer.ReplaceSelection(replacement); Publish(); return true;
    }
    private void CaptureGeometry(IDrawingContext context, TextLayout layout)
    {
        var text = layout.Request.Text;
        var clip = new Rect(0, 0, LayoutRect.Width, LayoutRect.Height);
        if (_geometry is { } current && current.Version == _version && current.Text == text && current.ClipBounds.Equals(clip)) return;
        _geometry = null;
        // Do not retain a drawing context or native layout. Bound this sample's per-glyph work.
        if (context is not ITextRangeGeometryContext measured || text.Length > 1024) return;
        var boundaries = StringInfo.ParseCombiningCharacters(text).Append(text.Length).ToArray();
        var carets = boundaries.Select(offset => measured.GetCaretBounds(layout, offset)).ToArray();
        var ranges = Enumerable.Range(0, boundaries.Length - 1).Select(index =>
            measured.GetTextRangeBounds(layout, boundaries[index], boundaries[index + 1] - boundaries[index])).ToArray();
        _geometry = new(_version, text, clip, boundaries, carets, ranges);
    }
    public bool TryGetSemanticTextGeometry(out DrawingSemanticTextGeometry geometry)
    {
        if (_preview.Length == 0) return TryGetSemanticTextEditingGeometry(out geometry);
        geometry = null!; return false;
    }
    public bool TryGetSemanticTextEditingGeometry(out DrawingSemanticTextGeometry geometry)
    {
        if (!IsDisposed && IsVisible && _geometry is { } current && current.Text == DisplayText && current.Version == _version)
        { geometry = current; return true; }
        geometry = null!; return false;
    }
    public bool ScrollSemanticTextRangeIntoView(int start, int end) =>
        !IsDisposed && IsVisible && IsInputEnabled && _geometry is { } current &&
        current.Version == _version && current.Text == DisplayText &&
        start >= 0 && end >= start && end <= current.Text.Length &&
        current.TryGetCaretBounds(start, out var first) && current.TryGetCaretBounds(end, out var last) &&
        first.Left >= current.ClipBounds.Left && first.Right <= current.ClipBounds.Right &&
        last.Left >= current.ClipBounds.Left && last.Right <= current.ClipBounds.Right &&
        first.Top >= current.ClipBounds.Top && first.Bottom <= current.ClipBounds.Bottom &&
        last.Top >= current.ClipBounds.Top && last.Bottom <= current.ClipBounds.Bottom;
}
