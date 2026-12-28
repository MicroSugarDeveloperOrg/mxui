using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Theme-owned solid, dashed or dotted divider ink; layout remains in DrawControls.</summary>
public sealed class AntDesignDividerLine : DrawingControl
{
    public static readonly BindableProperty<AntDesignDividerLine, Orientation> OrientationProperty = BindableProperty<AntDesignDividerLine, Orientation>.Create(nameof(Orientation), Orientation.Horizontal, options: BindablePropertyOptions.AffectsRender);
    public Orientation Orientation { get => GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly BindableProperty<AntDesignDividerLine, DividerVariant> VariantProperty = BindableProperty<AntDesignDividerLine, DividerVariant>.Create(nameof(Variant), DividerVariant.Solid, options: BindablePropertyOptions.AffectsRender);
    public DividerVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (Background is not SolidColorBrush brush || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        var horizontal = Orientation == Orientation.Horizontal; var length = horizontal ? LayoutRect.Width : LayoutRect.Height;
        var thickness = horizontal ? LayoutRect.Height : LayoutRect.Width;
        if (Variant == DividerVariant.Solid) { context.FillRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), brush.Color); return; }
        var dash = Variant == DividerVariant.Dotted ? thickness : 3 * thickness; var step = dash + 2 * thickness;
        for (double offset = 0; offset < length; offset += step)
        {
            var extent = Math.Min(dash, length - offset); var bounds = horizontal ? new Rect(offset, 0, extent, thickness) : new Rect(0, offset, thickness, extent);
            if (Variant == DividerVariant.Dotted) context.FillEllipse(bounds, brush.Color); else context.FillRectangle(bounds, brush.Color);
        }
    }
}
