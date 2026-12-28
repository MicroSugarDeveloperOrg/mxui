using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Scales a borrowed child's natural layout in a private visual node; user transforms stay intact.</summary>
public class DrawingViewbox : DrawingDecorator, IDrawingViewbox
{
    private sealed class ScalePanel : DrawingPanel { internal ScalePanel() : base(DrawingChildRelationship.Visual) { } }
    private readonly ScalePanel _scale = new();
    internal bool OwnsScaleVisual(IDrawingElement visual) => ReferenceEquals(_scale, visual);
    public static readonly BindableProperty<DrawingViewbox, ImageStretch> StretchProperty =
        BindableProperty<DrawingViewbox, ImageStretch>.Create(nameof(Stretch), ImageStretch.Uniform,
            validateValue: static (_, v) => v is ImageStretch.None or ImageStretch.Fill or ImageStretch.Uniform or ImageStretch.UniformToFill,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingViewbox, StretchDirection> StretchDirectionProperty =
        BindableProperty<DrawingViewbox, StretchDirection>.Create(nameof(StretchDirection), StretchDirection.Both,
            validateValue: static (_, v) => v is StretchDirection.Both or StretchDirection.UpOnly or StretchDirection.DownOnly,
            options: BindablePropertyOptions.AffectsMeasure);
    public ImageStretch Stretch { get => GetValue(StretchProperty); set => SetValue(StretchProperty, value); }
    public StretchDirection StretchDirection { get => GetValue(StretchDirectionProperty); set => SetValue(StretchDirectionProperty, value); }
    protected override void OnChildChanging() { _scale.Children.Clear(); base.OnChildChanging(); }
    protected override void OnChildChanged()
    {
        Present(null);
        if (Child is { } child) { _scale.Children.Add(child); Present(_scale); }
        base.OnChildChanged();
    }
    private Size Scale(Size available, Size natural)
    {
        var x = natural.Width > 0 && !double.IsInfinity(available.Width) ? available.Width / natural.Width : double.PositiveInfinity;
        var y = natural.Height > 0 && !double.IsInfinity(available.Height) ? available.Height / natural.Height : double.PositiveInfinity;
        if (double.IsInfinity(x)) x = double.IsInfinity(y) ? 1 : y;
        if (double.IsInfinity(y)) y = x;
        if (Stretch == ImageStretch.None) x = y = 1;
        else if (Stretch != ImageStretch.Fill) x = y = Stretch == ImageStretch.Uniform ? Math.Min(x, y) : Math.Max(x, y);
        if (StretchDirection == StretchDirection.UpOnly) { x = Math.Max(1, x); y = Math.Max(1, y); }
        if (StretchDirection == StretchDirection.DownOnly) { x = Math.Min(1, x); y = Math.Min(1, y); }
        return new Size(x, y);
    }
    protected override Size MeasureOverride(Size constraint)
    {
        if (Child is not { IsDisposed: false } child) return Size.Zero;
        child.Measure(double.PositiveInfinity, double.PositiveInfinity); var scale = Scale(constraint, child.DesiredSize);
        return new Size(child.DesiredSize.Width * scale.Width, child.DesiredSize.Height * scale.Height);
    }
    protected override void ArrangeOverride(Size size)
    {
        if (Child is not { IsDisposed: false } child) return;
        var natural = child.DesiredSize; var scale = Scale(size, natural);
        // Zero-area slots need no non-invertible transform (hit testing requires an inverse).
        _scale.IsVisible = scale.Width > 0 && scale.Height > 0;
        if (!_scale.IsVisible) return;
        _scale.RenderTransform = DrawingTransform.Scaling(scale.Width, scale.Height);
        _scale.Arrange(new Rect((size.Width - natural.Width * scale.Width) / 2, (size.Height - natural.Height * scale.Height) / 2, natural.Width, natural.Height));
        child.Arrange(new Rect(natural));
    }
    protected override void OnDispose() { _scale.Children.Clear(); _scale.Dispose(); base.OnDispose(); }
}
