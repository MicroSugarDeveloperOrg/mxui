using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Single-child layout transform. The transformed bounding box participates in layout;
/// the child's own render transform and binding providers are never overwritten.</summary>
public partial class DrawingLayoutTransformControl : DrawingDecorator
{
    private sealed class TransformPanel : DrawingPanel { internal TransformPanel() : base(DrawingChildRelationship.Visual) { } }
    private readonly TransformPanel _panel = new();
    public static readonly BindableProperty<DrawingLayoutTransformControl, DrawingTransform> TransformProperty =
        BindableProperty<DrawingLayoutTransformControl, DrawingTransform>.Create(nameof(Transform), DrawingTransform.Identity,
            validateValue: static (_, v) => Valid(v), options: BindablePropertyOptions.AffectsMeasure);
    public DrawingTransform Transform { get => GetValue(TransformProperty); set => SetValue(TransformProperty, value); }
    private static bool Valid(DrawingTransform value) { try { value.Inverse(); return true; } catch (ArgumentOutOfRangeException) { return false; } }
    protected override void OnChildChanging() { _panel.Children.Clear(); base.OnChildChanging(); }
    protected override void OnChildChanged()
    { Present(null); if (Child is { } child) { _panel.Children.Add(child); Present(_panel); } base.OnChildChanged(); }
    private static double Clean(double v) => Math.Abs(v) < 1e-12 ? 0 : Math.Abs(v);
    private Size Available(Size available)
    {
        var transform = Effective; var a = Clean(transform.M11); var b = Clean(transform.M21);
        var c = Clean(transform.M12); var d = Clean(transform.M22);
        // Largest-area local rectangle satisfying both transformed size constraints.
        // Each row bounds width/height even for a 90-degree rotation; infinity stays unbounded.
        double Limit(double extent, double coefficient) => coefficient == 0 || double.IsInfinity(extent) ? double.PositiveInfinity : extent / coefficient;
        var maxW = Math.Min(Limit(available.Width, a), Limit(available.Height, c));
        var maxH = Math.Min(Limit(available.Width, b), Limit(available.Height, d));
        if (a == 0 || b == 0) { if (c == 0 || d == 0) return new Size(maxW, maxH); }
        if (double.IsInfinity(maxW)) return new Size(maxW, maxH);
        double Height(double width) => Math.Max(0, Math.Min(b == 0 ? double.PositiveInfinity : (available.Width - a * width) / b,
            d == 0 ? double.PositiveInfinity : (available.Height - c * width) / d));
        double bestW = maxW, bestH = Height(maxW), bestArea = bestW * bestH;
        void Candidate(double width)
        {
            if (double.IsNaN(width) || double.IsInfinity(width) || width < 0 || width > maxW) return;
            var height = Height(width); var area = width * height;
            if (area > bestArea || double.IsNaN(bestArea)) { bestW = width; bestH = height; bestArea = area; }
        }
        if (a != 0) Candidate(available.Width / (2 * a));
        if (c != 0) Candidate(available.Height / (2 * c));
        if (a * d != b * c) Candidate((available.Width * d - available.Height * b) / (a * d - b * c));
        return new Size(bestW, bestH);
    }
    private Rect TransformedBounds(Size size)
    {
        var transform = Effective;
        var a = transform.TransformPoint(new Point(0, 0));
        var b = transform.TransformPoint(new Point(size.Width, 0));
        var c = transform.TransformPoint(new Point(0, size.Height));
        var d = transform.TransformPoint(new Point(size.Width, size.Height));
        var x = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)); var y = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        return new Rect(x, y, Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - x, Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - y);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { IsDisposed: false } child) return Size.Zero;
        var available = Available(constraint); child.Measure(available.Width, available.Height);
        var bounds = TransformedBounds(child.DesiredSize); return new Size(bounds.Width, bounds.Height);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (Child is not { IsDisposed: false } child) return;
        var natural = child.DesiredSize; var bounds = TransformedBounds(natural);
        _panel.RenderTransform = DrawingTransform.Translation(-bounds.X, -bounds.Y).Concat(Effective);
        _panel.ClipToBounds = false;
        _panel.Arrange(new Rect(natural)); child.Arrange(new Rect(natural));
    }
    protected override void OnDispose() { if (LayoutTransform is { } source) source.Changed -= LayoutTransformChanged; _panel.Children.Clear(); _panel.Dispose(); base.OnDispose(); }
}
