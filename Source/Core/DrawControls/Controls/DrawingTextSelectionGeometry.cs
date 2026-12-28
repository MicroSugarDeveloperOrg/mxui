using System.Globalization;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

internal static class DrawingTextSelectionGeometry
{
    internal static Rect VisibleSelectionAnchor(IDrawingElement owner, IReadOnlyList<Rect> ranges, Rect viewport)
    {
        if (!ToRoot(owner, out var root, out var matrix) || root is null) return Rect.Zero;
        var visible = MapBounds(matrix, viewport);
        for (var node = owner.VisualParent; node is not null; node = node.VisualParent)
        {
            if (!node.ClipToBounds && !ReferenceEquals(node, root)) continue;
            if (!ToRoot(node, out _, out var clipMatrix)) return Rect.Zero;
            visible = Intersect(visible, MapBounds(clipMatrix, new Rect(0, 0, node.LayoutRect.Width, node.LayoutRect.Height)));
        }
        if (visible.Width <= 0 || visible.Height <= 0) return Rect.Zero;
        // Use the visible part only. Its top and bottom let the host flip around
        // the whole visible selection, without covering lower-line handles.
        Rect? anchor = null;
        foreach (var local in ranges.Count == 0 ? new[] { viewport } : ranges)
        {
            var fragment = Intersect(visible, MapBounds(matrix, local));
            if (fragment.Width <= 0 || fragment.Height <= 0) continue;
            if (anchor is not { } current) anchor = fragment;
            else
            {
                var left = Math.Min(current.Left, fragment.Left); var right = Math.Max(current.Right, fragment.Right);
                var top = Math.Min(current.Top, fragment.Top);
                anchor = new Rect(left, top, right - left, Math.Max(current.Bottom, fragment.Bottom) - top);
            }
        }
        return anchor is { } result ? MapBounds(matrix.Inverse(), result) : Rect.Zero;
    }
    private static Rect Intersect(Rect a, Rect b)
    {
        var left = Math.Max(a.Left, b.Left); var top = Math.Max(a.Top, b.Top);
        return new Rect(left, top, Math.Max(0, Math.Min(a.Right, b.Right) - left), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - top));
    }
    internal static bool ValidHitPadding(Thickness value) => ValidInset(value.Left) && ValidInset(value.Top) && ValidInset(value.Right) && ValidInset(value.Bottom);
    private static bool ValidInset(double value) => DrawingRangeBase.Finite(value) && value >= 0;
    internal static Rect? HandleBounds(Rect caret, Rect viewport, double desiredSize)
    {
        if (viewport.Width <= 0 || viewport.Height <= 0 || caret.Height <= 0) return null;
        var size = Math.Min(desiredSize, Math.Min(viewport.Width, viewport.Height));
        return new Rect(Math.Max(viewport.Left, Math.Min(caret.X - size / 2, viewport.Right - size)),
            Math.Max(viewport.Top, Math.Min(caret.Bottom - size / 2, viewport.Bottom - size)), size, size);
    }
    internal static bool HitHandle(Rect? handle, Thickness padding, Rect client, Point point) => handle is { Width: > 0, Height: > 0 } rect &&
        point.X >= Math.Max(client.Left, rect.Left - padding.Left) && point.X <= Math.Min(client.Right, rect.Right + padding.Right) &&
        point.Y >= Math.Max(client.Top, rect.Top - padding.Top) && point.Y <= Math.Min(client.Bottom, rect.Bottom + padding.Bottom);
    internal static bool ToRoot(IDrawingElement element, out IDrawingElement? root, out DrawingTransform matrix)
    {
        matrix = DrawingTransform.Identity; root = null;
        for (var node = element; node is not null; node = node.VisualParent)
        {
            if (node.IsDisposed || !node.IsVisible) return false;
            if (node is IDrawingRoot) { root = node; return true; }
            matrix = DrawingTransform.Translation(node.LayoutRect.X, node.LayoutRect.Y)
                .Concat(DrawingPresentation.GetTransform(node)).Concat(matrix);
        }
        return false;
    }
    internal static Rect MapBounds(DrawingTransform matrix, Rect bounds)
    {
        var points = new[] { matrix.TransformPoint(new Point(bounds.Left, bounds.Top)), matrix.TransformPoint(new Point(bounds.Right, bounds.Top)),
            matrix.TransformPoint(new Point(bounds.Left, bounds.Bottom)), matrix.TransformPoint(new Point(bounds.Right, bounds.Bottom)) };
        var x = points.Min(point => point.X); var y = points.Min(point => point.Y);
        return new Rect(x, y, points.Max(point => point.X) - x, points.Max(point => point.Y) - y);
    }
    internal static int TouchTextOffset(IMultilineTextGeometryContext geometry, TextLayout layout, Point point, TextCaretPosition hit)
    {
        var text = layout.Request.Text;
        var starts = StringInfo.ParseCombiningCharacters(text);
        var index = Array.BinarySearch(starts, hit.TextPosition);
        if (index < 0) index = ~index;
        // A shared visual edge can be reported as the preceding cell's trailing
        // caret even when the finger is over the following glyph. Resolve the
        // containing native range instead of treating affinity as a glyph hit.
        foreach (var candidate in new[] { index, index - 1 })
        {
            if (candidate < 0 || candidate >= starts.Length) continue;
            var end = candidate + 1 < starts.Length ? starts[candidate + 1] : text.Length;
            foreach (var bounds in geometry.GetTextRangeBounds(layout, starts[candidate], end - starts[candidate]))
                if (bounds.Contains(point.X, point.Y)) return starts[candidate];
        }
        return hit.Affinity == TextCaretAffinity.Upstream && hit.TextPosition > 0 ? hit.TextPosition - 1 : hit.TextPosition;
    }
    // Latin/Arabic/Hebrew word runs are grouped; CJK, punctuation and emoji select one
    // complete text element. No surrogate, combining sequence or ZWJ cluster is split.
    internal static TextSelection WordAt(string text, int position)
    {
        var starts = StringInfo.ParseCombiningCharacters(text);
        if (starts.Length == 0) return new TextSelection(0, 0);
        var index = Array.BinarySearch(starts, Math.Min(position, text.Length - 1));
        if (index < 0) index = ~index - 1;
        bool Word(int i)
        {
            var c = char.IsSurrogatePair(text, starts[i]) ? char.ConvertToUtf32(text, starts[i]) : text[starts[i]];
            if (c is >= 0x3400 and <= 0x9fff or >= 0xf900 and <= 0xfaff or >= 0x20000 and <= 0x323af or >= 0x3040 and <= 0x30ff) return false;
            return CharUnicodeInfo.GetUnicodeCategory(text, starts[i]) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or
                UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.ConnectorPunctuation;
        }
        var first = index; var last = index;
        if (Word(index)) { while (first > 0 && Word(first - 1)) first--; while (last + 1 < starts.Length && Word(last + 1)) last++; }
        var end = last + 1 < starts.Length ? starts[last + 1] : text.Length;
        return new TextSelection(starts[first], end - starts[first]);
    }
}
