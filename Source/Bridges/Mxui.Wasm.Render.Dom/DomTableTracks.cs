using System.Runtime.InteropServices.JavaScript;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.Wasm.Rendering.Dom;

internal sealed partial class WasmDrawingSession
{
    private IDrawingNativeChildLayoutScope? TryBeginTableTracks(DrawingPanel panel)
    {
        if (ContentIdentities is not { } identities || panel.LayoutRect is not { Width: > 0, Height: > 0 } size ||
            panel.Children.Count == 0 ||
            panel.Children[0] is not IDrawingSemanticTablePartElement { SemanticTable: { } table } first ||
            !DomNativeControlPolicy.NativeTablePart(first)) return null;

        var vertical = first.SemanticRole == DrawingSemanticRole.Row;
        var positions = new List<(IDrawingElement Element, Rect Bounds)>(panel.Children.Count);
        var edges = new SortedSet<double>();
        int? zIndex = null;
        foreach (var child in panel.Children)
        {
            if (child.IsDisposed || !child.IsVisible || !ReferenceEquals(child.VisualParent, panel)) continue;
            if (child is not IDrawingSemanticTablePartElement part || !ReferenceEquals(part.SemanticTable, table) ||
                (vertical ? part.SemanticRole != DrawingSemanticRole.Row :
                    part.SemanticRole is not (DrawingSemanticRole.ColumnHeader or DrawingSemanticRole.Cell))) return null;
            var layer = child is IDrawingVisualState state ? state.ZIndex : 0;
            if (zIndex is { } expected && layer != expected) return null;
            zIndex = layer;
            var bounds = child.LayoutRect;
            if (bounds.IsEmpty || !double.IsFinite(bounds.Left) || !double.IsFinite(bounds.Right) ||
                !double.IsFinite(bounds.Top) || !double.IsFinite(bounds.Bottom)) return null;
            positions.Add((child, bounds));
            edges.Add(vertical ? bounds.Top : bounds.Left);
            edges.Add(vertical ? bounds.Bottom : bounds.Right);
        }
        if (positions.Count < 2 || edges.Count > 1000 || edges.Max - edges.Min > DomNativeControlPolicy.MaximumNativeScrollExtent) return null;

        // Each realized lane keeps its managed origin. Negative coordinates occur
        // at a partly visible first row or column; parent clips still apply.
        var lines = edges.ToArray();
        var tracks = new double[lines.Length - 1];
        for (var index = 0; index < tracks.Length; index++) tracks[index] = lines[index + 1] - lines[index];
        var indices = new Dictionary<IDrawingElement, int>(ReferenceEqualityComparer.Instance);
        var cells = new List<double>(positions.Count * 9);
        foreach (var (child, bounds) in positions)
        {
            var start = Array.BinarySearch(lines, vertical ? bounds.Top : bounds.Left);
            var span = Array.BinarySearch(lines, vertical ? bounds.Bottom : bounds.Right) - start;
            indices.Add(child, indices.Count);
            cells.Add(identities.GetId(child));
            cells.Add(vertical ? 1 : start + 1);
            cells.Add(vertical ? start + 1 : 1);
            cells.Add(vertical ? 1 : span);
            cells.Add(vertical ? span : 1);
            cells.Add(vertical ? bounds.X : lines[0]);
            cells.Add(vertical ? lines[0] : bounds.Y);
            cells.Add(bounds.Width);
            cells.Add(bounds.Height);
        }

        double[] columns = vertical ? [size.Width] : tracks;
        double[] rows = vertical ? tracks : [size.Height];
        var cellData = cells.ToArray();
        return new PageLayoutScope(this, indices, () => DomInterop.BeginTableTracks(ImmediateSession,
            size.Width, size.Height, columns, rows, cellData, vertical));
    }
}

internal static partial class DomInterop
{
    [JSImport("beginTableTracks", WasmDrawingInterop.Module)]
    internal static partial bool BeginTableTracks(JSObject session, double width, double height,
        double[] columns, double[] rows, double[] cells, bool vertical);
}
