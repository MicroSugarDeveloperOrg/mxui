using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard Layoutable.UseLayoutRounding (inherited): desired sizes round up and arranged edges round to the device
/// pixels of the element's scene, so borders and backgrounds land on whole pixels. Mxui keeps it off by default to preserve the
/// existing appearance; converted Avalonia pages turn it on at their root, matching Avalonia's default.</summary>
public abstract partial class DrawingElement
{
    public static readonly BindableProperty<DrawingElement, bool> UseLayoutRoundingProperty =
        BindableProperty<DrawingElement, bool>.Create(nameof(UseLayoutRounding), false, inherits: true,
            options: BindablePropertyOptions.AffectsMeasure | BindablePropertyOptions.AffectsArrange);
    public bool UseLayoutRounding { get => GetValue(UseLayoutRoundingProperty); set => SetValue(UseLayoutRoundingProperty, value); }

    // Advanced when any scene's device scale changes; a cached measure from an older epoch is recomputed (the scene invalidates
    // its root, and the epoch carries the remeasure through children whose constraints did not change).
    private static int s_layoutScaleEpoch;
    private int _measuredScaleEpoch;
    private bool _roundsLayout; // the effective (inherited) value, cached from the change callback
    internal static void AdvanceLayoutScaleEpoch() => s_layoutScaleEpoch++;
    private bool IsMeasureScaleCurrent => _measuredScaleEpoch == s_layoutScaleEpoch;

    private Point LayoutRoundingScale()
    {
        for (IDrawingElement? node = this; node is not null; node = node.VisualParent)
            if (node is DrawingScene scene) return scene.LayoutScale;
        return new Point(1, 1);
    }
    private Size RoundDesiredSize(Size size, Size constraint)
    {
        var scale = LayoutRoundingScale();
        return new Size(Math.Min(Up(size.Width, scale.X), Math.Max(size.Width, constraint.Width)),
            Math.Min(Up(size.Height, scale.Y), Math.Max(size.Height, constraint.Height)));
        // A few ulps of arithmetic noise must not add a whole pixel.
        static double Up(double value, double scale) => Math.Ceiling(value * scale - 1e-6) / scale;
    }
    // Edges (not origin and size separately) round, so adjacent siblings stay adjacent.
    private Rect RoundLayoutRect(Rect rect)
    {
        var scale = LayoutRoundingScale();
        var left = Near(rect.X, scale.X); var top = Near(rect.Y, scale.Y);
        return new Rect(left, top, Math.Max(0, Near(rect.X + rect.Width, scale.X) - left), Math.Max(0, Near(rect.Y + rect.Height, scale.Y) - top));
        static double Near(double value, double scale) => Math.Round(value * scale, MidpointRounding.AwayFromZero) / scale;
    }
}
