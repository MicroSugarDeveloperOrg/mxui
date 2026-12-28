using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Theme ink for a solid or pending dashed rail; no data realization or layout behavior.</summary>
public sealed class AntDesignTimelineRail : DrawingControl
{
    public static readonly BindableProperty<AntDesignTimelineRail, bool> IsDashedProperty = BindableProperty<AntDesignTimelineRail, bool>.Create(nameof(IsDashed), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsDashed { get => GetValue(IsDashedProperty); set => SetValue(IsDashedProperty, value); }
    protected override bool DrawOwnBackground => false;
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (Background is not SolidColorBrush brush || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        var width = LayoutRect.Width; var height = LayoutRect.Height;
        if (!IsDashed) { context.FillRectangle(new Rect(0, 0, width, height), brush.Color); return; }
        var vertical = height >= width; var length = vertical ? height : width;
        for (double offset = 0; offset < length; offset += 7)
        { var dash = Math.Min(4, length - offset); context.FillRectangle(vertical ? new Rect(0, offset, width, dash) : new Rect(offset, 0, dash, height), brush.Color); }
    }
}
