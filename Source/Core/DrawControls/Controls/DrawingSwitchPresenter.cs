using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional vector template part; the control has no built-in appearance.</summary>
public partial class DrawingSwitchPresenter : DrawingControl
{
    public static readonly BindableProperty<DrawingSwitchPresenter, bool?> IsCheckedProperty =
        BindableProperty<DrawingSwitchPresenter, bool?>.Create(nameof(IsChecked), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSwitchPresenter, Brush?> ThumbBrushProperty =
        BindableProperty<DrawingSwitchPresenter, Brush?>.Create(nameof(ThumbBrush), null, options: BindablePropertyOptions.AffectsRender);
    public bool? IsChecked { get => GetValue(IsCheckedProperty); set => SetValue(IsCheckedProperty, value); }
    public Brush? ThumbBrush { get => GetValue(ThumbBrushProperty); set => SetValue(ThumbBrushProperty, value); }
    /// <summary>Dragged knob position (0 off side … 1 on side), NaN when not dragging; bound from DrawingSwitch.KnobDragPosition.</summary>
    public static readonly BindableProperty<DrawingSwitchPresenter, double> DragPositionProperty =
        BindableProperty<DrawingSwitchPresenter, double>.Create(nameof(DragPosition), double.NaN, options: BindablePropertyOptions.AffectsRender);
    public double DragPosition { get => GetValue(DragPositionProperty); set => SetValue(DragPositionProperty, value); }
    private DrawingPath? _thumb; private Rect _thumbBounds;
    public DrawingSwitchPresenter() => IsHitTestVisible = false;
    protected override void OnDraw(IDrawingContext context)
    {
        if (Knob is not null || ThumbBrush is not { } brush) return;
        var diameter = Math.Max(0, Math.Min(LayoutRect.Width, LayoutRect.Height) - 4);
        if (diameter <= 0) return;
        var position = double.IsNaN(DragPosition) ? IsChecked == true ? 1 : 0 : Math.Max(0, Math.Min(1, DragPosition));
        var bounds = new Rect(2 + position * Math.Max(0, LayoutRect.Width - diameter - 4), 2, diameter, diameter);
        if (_thumb is null || !_thumbBounds.Equals(bounds)) { _thumbBounds = bounds; _thumb = new DrawingPathBuilder().AddEllipse(bounds).Build(); }
        DrawingBrushPainter.FillPath(context, _thumb, bounds, brush);
    }
}
