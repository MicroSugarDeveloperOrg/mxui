using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

public sealed class AntDesignAvatarLayout : DrawingPanel
{
    private DrawingAvatar? _owner;
    private readonly object _appearance = new();
    private bool _unloaded, _updating;
    public AntDesignAvatarLayout()
    { Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); }; }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        if (_updating) return;
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingAvatar;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; if (owner is not null) owner.PropertyChanged += Changed; }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (e.PropertyName is "AvatarSize" or "AvatarShape" or "AvatarDiameter" or "AvatarGap") Update(); }
    private double Diameter => _owner is null ? 32 : AvatarAssist.GetDiameter(_owner) > 0 ? AvatarAssist.GetDiameter(_owner) : AvatarAssist.GetSize(_owner) == AvatarSize.Small ? 24 : AvatarAssist.GetSize(_owner) == AvatarSize.Large ? 40 : 32;
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner) return;
        _updating = true;
        try
        {
            Set(owner, WidthProperty, Diameter); Set(owner, HeightProperty, Diameter);
            Set(owner, CornerRadiusProperty, new CornerRadius(AvatarAssist.GetShape(owner) == AvatarShape.Circle ? Diameter / 2 : AvatarAssist.GetSize(owner) == AvatarSize.Small ? 4 : AvatarAssist.GetSize(owner) == AvatarSize.Large ? 8 : 6));
        }
        finally { _updating = false; }
    }
    private void Set<T>(DrawingElement target, BindableProperty property, T value)
    { target.SetValueFromProvider(property, value, BindableValuePriority.StyleTrigger, _appearance); }
    protected override Size MeasureOverride(Size constraint)
    { Connect(); foreach (var child in Children) child.Measure(Diameter, Diameter); return new Size(Math.Min(constraint.Width, Diameter), Math.Min(constraint.Height, Diameter)); }
    protected override void ArrangeOverride(Size size) { foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
    private void Disconnect()
    {
        var owner = _owner; _owner = null;
        if (owner is null) return; owner.PropertyChanged -= Changed;
        if (!owner.IsDisposed) { owner.ClearValueFromProvider(WidthProperty, _appearance); owner.ClearValueFromProvider(HeightProperty, _appearance); owner.ClearValueFromProvider(CornerRadiusProperty, _appearance); }
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

public sealed class AntDesignAvatarGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignAvatarGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignAvatarGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (Foreground is not SolidColorBrush brush) return;
        var w = LayoutRect.Width; var h = LayoutRect.Height;
        context.FillEllipse(new Rect(w * .33, h * .12, w * .34, h * .34), brush.Color);
        context.FillPath(new DrawingPathBuilder().MoveTo(w * .12, h * .87).CubicTo(w * .12, h * .37, w * .88, h * .37, w * .88, h * .87).Close().Build(), brush.Color);
    }
}

public sealed class AntDesignAvatarContentLayout : DrawingDecorator
{
    public static readonly BindableProperty<AntDesignAvatarContentLayout, double> GapProperty = BindableProperty<AntDesignAvatarContentLayout, double>.Create(nameof(Gap), 4d, options: BindablePropertyOptions.AffectsMeasure);
    public double Gap { get => GetValue(GapProperty); set => SetValue(GapProperty, value); }
    protected override Size MeasureOverride(Size constraint)
    { Child?.Measure(Math.Max(0, constraint.Width - Gap * 2), constraint.Height); return Child is null ? Size.Zero : new Size(Child.DesiredSize.Width + Gap * 2, Child.DesiredSize.Height); }
    protected override void ArrangeOverride(Size size)
    { var gap = Math.Min(Math.Max(0, Gap), size.Width / 2); Child?.Arrange(new Rect(gap, 0, Math.Max(0, size.Width - gap * 2), size.Height)); }
}
