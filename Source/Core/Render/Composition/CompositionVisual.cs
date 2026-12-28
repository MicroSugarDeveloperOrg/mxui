namespace MicroSugar.Mxui.Rendering.Composition;

/// <summary>Typed animation token. Tokens are supplied by the framework, not property-name strings.</summary>
public sealed class CompositionProperty<T>
{
    public string Name { get; }
    internal Func<CompositionVisual, T> Read { get; }
    internal Action<CompositionVisual, T> Write { get; }
    internal CompositionProperty(string name, Func<CompositionVisual, T> read, Action<CompositionVisual, T> write)
    { Name = name; Read = read; Write = write; }
}

public class CompositionVisual : CompositionObject
{
    public static readonly CompositionProperty<double> OpacityProperty = new(nameof(Opacity), v => v._opacity, (v, x) => v.SetOpacity(x));
    public static readonly CompositionProperty<double> OffsetXProperty = new(nameof(OffsetX), v => v._offsetX, (v, x) => v.SetOffsetX(x));
    public static readonly CompositionProperty<double> OffsetYProperty = new(nameof(OffsetY), v => v._offsetY, (v, x) => v.SetOffsetY(x));
    public static readonly CompositionProperty<double> ScaleXProperty = new(nameof(ScaleX), v => v._scaleX, (v, x) => v.SetScaleX(x));
    public static readonly CompositionProperty<double> ScaleYProperty = new(nameof(ScaleY), v => v._scaleY, (v, x) => v.SetScaleY(x));
    public static readonly CompositionProperty<double> RotationAngleProperty = new(nameof(RotationAngle), v => v._angle, (v, x) => v.SetAngle(x));
    public static readonly CompositionProperty<double> CenterPointXProperty = new("CenterPoint.X", v => v._center.X, (v, x) => v.SetCenter(new Point(x, v._center.Y)));
    public static readonly CompositionProperty<double> CenterPointYProperty = new("CenterPoint.Y", v => v._center.Y, (v, x) => v.SetCenter(new Point(v._center.X, x)));
    // 3D projection of an independent layer (degrees, X then Y, perspective w = 1 − z / depth about CenterPoint). Scene
    // composition visuals do not project: writing these tokens to one throws instead of silently drawing it flat.
    public static readonly CompositionProperty<double> RotationAngleXProperty = new("RotationAngleX", _ => 0, (_, _) => ThrowProjection());
    public static readonly CompositionProperty<double> RotationAngleYProperty = new("RotationAngleY", _ => 0, (_, _) => ThrowProjection());
    /// <summary>Viewer distance of an independent layer projection in DIPs; 0 disables perspective. A fixed layer parameter.</summary>
    public static readonly CompositionProperty<double> PerspectiveDepthProperty = new("PerspectiveDepth", _ => 0, (_, _) => ThrowProjection());
    private static void ThrowProjection() => throw new NotSupportedException("3D projection tokens apply to independent composition layers only.");
    private double _opacity = 1, _offsetX, _offsetY, _scaleX = 1, _scaleY = 1, _angle;
    private Point _center;
    private Rect _bounds;
    private Rect? _clip;
    /// <summary>Local rectangle applied after this visual's transform and before its content and
    /// children. Null disables clipping; an empty rectangle clips everything.</summary>
    public Rect? Clip
    {
        get { CheckAccess(); return _clip; }
        set
        {
            CheckAccess();
            if (value is { } bounds)
            {
                Finite(bounds.X); Finite(bounds.Y); Finite(bounds.Width); Finite(bounds.Height); Finite(bounds.Right); Finite(bounds.Bottom);
                if (bounds.Width < 0 || bounds.Height < 0) throw new ArgumentOutOfRangeException(nameof(value));
            }
            if (_clip == value) return;
            _clip = value; Changed();
        }
    }
    public CompositionContainerVisual? Parent { get; internal set; }
    public Rect Bounds { get { CheckAccess(); return _bounds; } }
    public double Opacity { get { CheckAccess(); return _opacity; } set => SetBase(OpacityProperty, value); }
    public double OffsetX { get { CheckAccess(); return _offsetX; } set => SetBase(OffsetXProperty, value); }
    public double OffsetY { get { CheckAccess(); return _offsetY; } set => SetBase(OffsetYProperty, value); }
    public double ScaleX { get { CheckAccess(); return _scaleX; } set => SetBase(ScaleXProperty, value); }
    public double ScaleY { get { CheckAccess(); return _scaleY; } set => SetBase(ScaleYProperty, value); }
    public double RotationAngle { get { CheckAccess(); return _angle; } set => SetBase(RotationAngleProperty, value); }
    public Point CenterPoint
    {
        get { CheckAccess(); return _center; }
        set
        {
            CheckAccess(); Finite(value.X); Finite(value.Y);
            if (Math.Abs(value.X) > 1e12 || Math.Abs(value.Y) > 1e12) throw new ArgumentOutOfRangeException(nameof(value));
            Compositor.StopAnimation(this, CenterPointXProperty, restore: false);
            Compositor.StopAnimation(this, CenterPointYProperty, restore: false);
            SetCenter(value);
        }
    }
    public DrawingTransform Transform
    {
        get
        {
            CheckAccess();
            return DrawingTransform.Translation(_offsetX + _center.X, _offsetY + _center.Y)
                .Concat(DrawingTransform.Rotation(_angle)).Concat(DrawingTransform.Scaling(_scaleX, _scaleY))
                .Concat(DrawingTransform.Translation(-_center.X, -_center.Y));
        }
    }
    internal CompositionVisual(MxuiCompositor compositor) : base(compositor) { }
    /// <summary>Validate access and lifetime before assigning an external child visual.</summary>
    public void CheckPublicAccess() => CheckAccess();
    /// <summary>Publish layout bounds without triggering layout. Controls use their own layout engine.</summary>
    public void PublishBounds(Rect bounds)
    {
        CheckAccess(); Finite(bounds.X); Finite(bounds.Y); Finite(bounds.Width); Finite(bounds.Height); Finite(bounds.Right); Finite(bounds.Bottom);
        if (bounds.Width < 0 || bounds.Height < 0) throw new ArgumentOutOfRangeException(nameof(bounds));
        if (_bounds.Equals(bounds)) return;
        _bounds = bounds; Changed();
    }
    internal void SetPresentation(CompositionProperty<double> property, double value) => SetBase(property, value);
    private void SetBase(CompositionProperty<double> property, double value)
    {
        CheckAccess(); Validate(property, value);
        Compositor.StopAnimation(this, property, restore: false);
        property.Write(this, value);
    }
    internal static void Validate(CompositionProperty<double> property, double value)
    {
        Finite(value);
        if (Math.Abs(value) > 1e12 ||
            (ReferenceEquals(property, ScaleXProperty) || ReferenceEquals(property, ScaleYProperty)) && Math.Abs(value) > 1e8)
            throw new ArgumentOutOfRangeException(nameof(value), "Presentation value is outside the supported numeric range.");
        if (ReferenceEquals(property, OpacityProperty) && (value < 0 || value > 1) ||
            (ReferenceEquals(property, ScaleXProperty) || ReferenceEquals(property, ScaleYProperty)) && Math.Abs(value) < 1e-8 ||
            ReferenceEquals(property, PerspectiveDepthProperty) && value < 0)
            throw new ArgumentOutOfRangeException(nameof(value));
    }
    internal static void Finite(double value)
    { if (double.IsNaN(value) || double.IsInfinity(value)) throw new ArgumentOutOfRangeException(nameof(value)); }
    private void Set(ref double field, double value) { CheckAccess(); if (field == value) return; field = value; Changed(); }
    private void SetOpacity(double value) => Set(ref _opacity, value);
    private void SetOffsetX(double value) => Set(ref _offsetX, value);
    private void SetOffsetY(double value) => Set(ref _offsetY, value);
    private void SetScaleX(double value) => Set(ref _scaleX, value);
    private void SetScaleY(double value) => Set(ref _scaleY, value);
    private void SetAngle(double value) => Set(ref _angle, value);
    private void SetCenter(Point value) { CheckAccess(); if (_center.Equals(value)) return; _center = value; Changed(); }
    public CompositionAnimationHandle StartAnimation(CompositionProperty<double> property, CompositionDoubleKeyFrameAnimation animation)
        => Compositor.StartAnimation(this, property, animation);
    public CompositionExpressionHandle StartAnimation(CompositionProperty<double> property, CompositionExpressionAnimation animation)
        => Compositor.StartExpression(this, property, animation);
    public MicroSugar.Mxui.Animations.AnimationGroup StartOffsetAnimation(CompositionPointKeyFrameAnimation animation)
        => StartPointAnimation(OffsetXProperty, OffsetYProperty, animation);
    public MicroSugar.Mxui.Animations.AnimationGroup StartScaleAnimation(CompositionPointKeyFrameAnimation animation)
        => StartPointAnimation(ScaleXProperty, ScaleYProperty, animation);
    public MicroSugar.Mxui.Animations.AnimationGroup StartCenterPointAnimation(CompositionPointKeyFrameAnimation animation)
        => StartPointAnimation(CenterPointXProperty, CenterPointYProperty, animation);
    private MicroSugar.Mxui.Animations.AnimationGroup StartPointAnimation(CompositionProperty<double> x, CompositionProperty<double> y, CompositionPointKeyFrameAnimation animation)
    {
        CheckAccess();
        if (animation is null) throw new ArgumentNullException(nameof(animation));
        // Validate both axes before replacing either existing provider.
        animation.X.Freeze(x, x.Read(this)); animation.Y.Freeze(y, y.Read(this));
        using var update = Compositor.BeginUpdate();
        var first = StartAnimation(x, animation.X);
        try { return new(first, StartAnimation(y, animation.Y)); } catch { first.Dispose(); throw; }
    }
    protected override void DisposeCore()
    {
        Compositor.CancelAnimations(this);
        Parent?.Children.Remove(this);
    }
}
