using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

public sealed class AntDesignFeedbackGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignFeedbackGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignFeedbackGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignFeedbackGlyph, AlertStatus> StatusProperty = BindableProperty<AntDesignFeedbackGlyph, AlertStatus>.Create(nameof(Status), AlertStatus.Info, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignFeedbackGlyph, bool> IsEmptyProperty = BindableProperty<AntDesignFeedbackGlyph, bool>.Create(nameof(IsEmpty), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignFeedbackGlyph, bool> IsSimpleProperty = BindableProperty<AntDesignFeedbackGlyph, bool>.Create(nameof(IsSimple), false, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public AlertStatus Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public bool IsEmpty { get => GetValue(IsEmptyProperty); set => SetValue(IsEmptyProperty, value); }
    public bool IsSimple { get => GetValue(IsSimpleProperty); set => SetValue(IsSimpleProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (Foreground is not SolidColorBrush brush) return;
        var width = LayoutRect.Width; var height = LayoutRect.Height; if (width <= 0 || height <= 0) return;
        var color = brush.Color;
        if (IsEmpty)
        {
            var pale = Color.FromArgb((byte)(color.A * .18), color.R, color.G, color.B);
            context.FillEllipse(new Rect(width * .04, height * .75, width * .92, height * .2), pale);
            var path = new DrawingPathBuilder().MoveTo(width * .12, height * .44).LineTo(width * .29, height * .13)
                .LineTo(width * .72, height * .13).LineTo(width * .89, height * .44).LineTo(width * .89, height * .8)
                .LineTo(width * .12, height * .8).Close().Build();
            context.FillPath(path, pale); context.StrokePath(path, color, IsSimple ? 1 : 1.5);
            var lip = new DrawingPathBuilder().MoveTo(width * .12, height * .44).LineTo(width * .36, height * .44)
                .LineTo(width * .42, height * .56).LineTo(width * .59, height * .56).LineTo(width * .65, height * .44).LineTo(width * .89, height * .44).Build();
            context.StrokePath(lip, color, IsSimple ? 1 : 1.5); return;
        }
        var d = Math.Min(width, height); var x = (width - d) / 2; var y = (height - d) / 2;
        context.FillEllipse(new Rect(x, y, d, d), color);
        var white = Colors.White; var stroke = Math.Max(1.5, d * .075);
        Point At(double px, double py) => new(x + d * px, y + d * py);
        if (Status == AlertStatus.Success)
        { context.DrawLine(At(.25, .51), At(.43, .68), white, stroke); context.DrawLine(At(.43, .68), At(.76, .31), white, stroke); }
        else if (Status == AlertStatus.Error)
        { context.DrawLine(At(.32, .32), At(.68, .68), white, stroke); context.DrawLine(At(.68, .32), At(.32, .68), white, stroke); }
        else
        {
            var warning = Status == AlertStatus.Warning;
            context.DrawLine(At(.5, warning ? .25 : .44), At(.5, warning ? .57 : .75), white, stroke);
            context.FillEllipse(new Rect(x + d * .45, y + d * (warning ? .69 : .23), d * .1, d * .1), white);
        }
    }
}
