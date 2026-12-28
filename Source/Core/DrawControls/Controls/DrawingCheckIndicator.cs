using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional vector template part; the theme supplies size, chrome and marker brush.</summary>
public class DrawingCheckIndicator : DrawingControl
{
    protected override Type? LayoutInkBoundsOwner => typeof(DrawingCheckIndicator);
    private DrawingPath? _marker;
    private Size _markerSize;
    private bool _markerRound;
    public static readonly BindableProperty<DrawingCheckIndicator, bool?> IsCheckedProperty =
        BindableProperty<DrawingCheckIndicator, bool?>.Create(nameof(IsChecked), false,
            defaultBindingMode: BindingMode.TwoWay,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingCheckIndicator, bool> IsRoundProperty =
        BindableProperty<DrawingCheckIndicator, bool>.Create(nameof(IsRound), false,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingCheckIndicator, Brush?> ForegroundProperty =
        BindableProperty<DrawingCheckIndicator, Brush?>.Create(nameof(Foreground), null,
            options: BindablePropertyOptions.AffectsRender);
    public bool? IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }
    public bool IsRound { get => GetValue(IsRoundProperty); set => SetValue(IsRoundProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public DrawingCheckIndicator() => IsHitTestVisible = false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (IsChecked == false || Foreground is not { } brush) return;
        var width = LayoutRect.Width; var height = LayoutRect.Height;
        if (width <= 0 || height <= 0) return;
        if (IsChecked is null)
            DrawingBrushPainter.FillRectangle(context, new Rect(width * .25, height * .44, width * .5, height * .12), brush);
        else
        {
            // Only immutable logical geometry is reused. Brushes, DPI, transforms and
            // native resources still belong to the current renderer/session.
            var round = IsRound;
            var bounds = round ? new Rect(width * .25, height * .25, width * .5, height * .5) : new Rect(0, 0, width, height);
            if (_marker is null || _markerSize != LayoutRect.Size || _markerRound != round)
            {
                _markerSize = LayoutRect.Size; _markerRound = round;
                _marker = round ? new DrawingPathBuilder().AddEllipse(bounds).Build() : new DrawingPathBuilder().MoveTo(width * .18, height * .50)
                    .LineTo(width * .27, height * .41).LineTo(width * .43, height * .57)
                    .LineTo(width * .73, height * .27).LineTo(width * .82, height * .36)
                    .LineTo(width * .43, height * .75).Close().Build();
            }
            DrawingBrushPainter.FillPath(context, _marker, bounds, brush);
        }
    }
}
