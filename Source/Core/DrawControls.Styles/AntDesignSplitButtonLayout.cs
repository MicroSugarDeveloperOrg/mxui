using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Compact button seam and geometry. Commands and popup lifetime belong to DrawingSplitButton.</summary>
public sealed class AntDesignSplitButtonLayout : DrawingPanel
{
    private DrawingSplitButton? _owner;
    private readonly object _appearance = new();
    private readonly List<(DrawingElement Target, BindableProperty Property)> _values = new();
    private bool _updating, _unloaded;
    public AntDesignSplitButtonLayout()
    {
        ClipToBounds = false;
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingSplitButton;
        if (!ReferenceEquals(owner, _owner))
        { Disconnect(); _owner = owner; if (owner is not null) { owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged; } }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e)
    { if (!_updating) { Update(); if (e.PropertyName is nameof(CornerRadius) or nameof(FlowDirection) or "ButtonSize") InvalidateMeasure(); } }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) Update(); }
    private void Set(DrawingElement target, BindableProperty property, object? value)
    {
        if (!_values.Any(v => ReferenceEquals(v.Target, target) && ReferenceEquals(v.Property, property))) _values.Add((target, property));
        target.SetValueFromProvider(property, value, BindableValuePriority.StyleTrigger, _appearance);
    }
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner || Children.Count < 2) return;
        _updating = true;
        try
        {
            var rtl = DrawingFlowLayout.IsRightToLeft(owner); var radius = owner.CornerRadius;
            Set((DrawingElement)Children[0], CornerRadiusProperty, AntDesignCornerGeometry.Keep(radius, !rtl, rtl, rtl, !rtl));
            var secondary = (DrawingButton)Children[1];
            if (SplitButtonAssist.GetIcon(owner) is { } icon) Set(secondary, DrawingContentControl.ContentProperty, icon);
            else secondary.ClearValueFromProvider(DrawingContentControl.ContentProperty, _appearance);
            Set(secondary, CornerRadiusProperty, AntDesignCornerGeometry.Keep(radius, rtl, !rtl, !rtl, rtl));
            Set(secondary, DrawingContentControl.PaddingProperty, new Thickness(0));
            Set(secondary, IsEnabledProperty, owner.CanOpenDropDown);
        }
        finally { _updating = false; }
    }
    private double SecondaryWidth => ButtonAssist.GetSize(_owner!) == ButtonSize.Small ? 24 : ButtonAssist.GetSize(_owner!) == ButtonSize.Large ? 40 : 32;
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); if (_owner is null || Children.Count < 2) return Size.Zero;
        var side = SecondaryWidth;
        Children[0].Measure(Math.Max(0, constraint.Width - side + 1), constraint.Height);
        Children[1].Measure(side, constraint.Height);
        if (Children.Count > 2) Children[2].Measure(constraint.Width, constraint.Height);
        Update();
        return new Size(Children[0].DesiredSize.Width + side - 1, Math.Max(Children[0].DesiredSize.Height, Children[1].DesiredSize.Height));
    }
    protected override void ArrangeOverride(Size size)
    {
        if (_owner is null || Children.Count < 2) return;
        var side = Math.Min(size.Width, SecondaryWidth);
        // Arrange accepts logical slots; the framework mirrors them for an RTL parent.
        Children[0].Arrange(new Rect(0, 0, Math.Max(0, size.Width - side + 1), size.Height));
        Children[1].Arrange(new Rect(size.Width - side, 0, side, size.Height));
        if (Children.Count > 2) Children[2].Arrange(new Rect(0, 0, size.Width, size.Height));
    }
    private void Disconnect()
    {
        if (_owner is not null) { _owner.PropertyChanged -= Changed; _owner.StyleChanged -= StateChanged; }
        foreach (var (target, property) in _values) if (!target.IsDisposed) target.ClearValueFromProvider(property, _appearance);
        _values.Clear(); _owner = null;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

/// <summary>Default dropdown action icon, independent of font glyph coverage.</summary>
public sealed class AntDesignSplitButtonGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignSplitButtonGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignSplitButtonGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public AntDesignSplitButtonGlyph() { IsHitTestVisible = false; Width = 14; Height = 14; }
    protected override void OnDraw(IDrawingContext context)
    {
        Brush? brush = Foreground;
        if (brush is null) for (var parent = VisualParent; parent is not null; parent = parent.VisualParent)
        {
            if (parent is DrawingContentPresenter { Foreground: { } foreground }) { brush = foreground; break; }
            if (parent is DrawingButton { Foreground: { } buttonForeground }) { brush = buttonForeground; break; }
        }
        if (brush is null) return;
        for (var i = 0; i < 3; i++)
        {
            var dot = new Rect(LayoutRect.Width / 2 - 5 + i * 4, LayoutRect.Height / 2 - 1, 2, 2);
            AntDesignBrushPainter.FillPath(context, new DrawingPathBuilder().AddEllipse(dot).Build(), dot, brush);
        }
    }
}
