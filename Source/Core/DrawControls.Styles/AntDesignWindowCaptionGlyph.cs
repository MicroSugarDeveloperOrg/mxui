using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Default theme artwork only; a third-party template can replace it entirely.</summary>
public sealed class AntDesignWindowCaptionGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignWindowCaptionGlyph, WindowCaptionButtons> RoleProperty =
        BindableProperty<AntDesignWindowCaptionGlyph, WindowCaptionButtons>.Create(nameof(Role), WindowCaptionButtons.Close, options: BindablePropertyOptions.AffectsRender);
    public WindowCaptionButtons Role { get => GetValue(RoleProperty); set => SetValue(RoleProperty, value); }
    public static readonly BindableProperty<AntDesignWindowCaptionGlyph, bool> IsRestoreProperty =
        BindableProperty<AntDesignWindowCaptionGlyph, bool>.Create(nameof(IsRestore), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsRestore { get => GetValue(IsRestoreProperty); set => SetValue(IsRestoreProperty, value); }
    public static readonly BindableProperty<AntDesignWindowCaptionGlyph, Brush?> StrokeBrushProperty =
        BindableProperty<AntDesignWindowCaptionGlyph, Brush?>.Create(nameof(StrokeBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? StrokeBrush { get => GetValue(StrokeBrushProperty); set => SetValue(StrokeBrushProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (StrokeBrush is not SolidColorBrush brush) return;
        var x = (LayoutRect.Width - 10) / 2; var y = (LayoutRect.Height - 10) / 2;
        void Line(double ax, double ay, double bx, double by) => context.DrawLine(new(x + ax, y + ay), new(x + bx, y + by), brush.Color, 1);
        void Box(double left, double top, double right, double bottom)
        { Line(left, top, right, top); Line(right, top, right, bottom); Line(right, bottom, left, bottom); Line(left, bottom, left, top); }
        if (Role == WindowCaptionButtons.Minimize) Line(0, 5.5, 10, 5.5);
        else if (Role == WindowCaptionButtons.Maximize)
        {
            if (!IsRestore) Box(.5, .5, 9.5, 9.5);
            else { Box(.5, 2.5, 7.5, 9.5); Line(2.5, 2.5, 2.5, .5); Line(2.5, .5, 9.5, .5); Line(9.5, .5, 9.5, 7.5); Line(9.5, 7.5, 7.5, 7.5); }
        }
        else { Line(.5, .5, 9.5, 9.5); Line(9.5, .5, .5, 9.5); }
    }
}
