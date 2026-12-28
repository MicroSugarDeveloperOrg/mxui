using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Scoped tag colors and inline slots; closing and checking belong to DrawingTag.</summary>
public sealed class AntDesignTagLayout : DrawingPanel
{
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> TextToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagTextToken", null);
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> FillToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagFillToken", null);
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> BorderToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagBorderToken", null);
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> DisabledToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagDisabledToken", null);
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> LightToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagLightToken", null);
    private static readonly BindableProperty<AntDesignTagLayout, Brush?> PrimaryToken = BindableProperty<AntDesignTagLayout, Brush?>.Create("TagPrimaryToken", null);
    private DrawingTag? _owner;
    private readonly object _appearance = new();
    private bool _updating, _unloaded;
    private Brush? _lastForeground, _lastBackground, _lastBorder;
    private bool _applied;
    public AntDesignTagLayout()
    {
        SetDynamicResource(TextToken, "antd.text"); SetDynamicResource(FillToken, "antd.fill-tertiary"); SetDynamicResource(BorderToken, "antd.border");
        SetDynamicResource(DisabledToken, "antd.text-disabled"); SetDynamicResource(LightToken, "antd.text-light"); SetDynamicResource(PrimaryToken, "antd.primary");
        Loaded += (_, _) => { _unloaded = false; Connect(); }; Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    private void Connect()
    {
        var owner = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingTag;
        if (!ReferenceEquals(owner, _owner)) { Disconnect(); _owner = owner; if (owner is not null) { owner.PropertyChanged += Changed; owner.StyleChanged += StateChanged; } }
        Update();
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) { if (!_updating) Update(); }
    private void StateChanged(object? sender, EventArgs e) { if (!_updating) Update(); }
    private void Update()
    {
        if (_updating || _owner is not { IsDisposed: false } owner) return;
        _updating = true;
        try
        {
            var accent = TagAssist.GetAccent(owner) ?? GetValue(PrimaryToken);
            var tone = TagAssist.GetTone(owner); var variant = TagAssist.GetVariant(owner);
            Brush? foreground = GetValue(TextToken), background = GetValue(FillToken), border = GetValue(BorderToken);
            if (owner.IsCheckable)
            {
                background = owner.IsChecked == true ? accent : owner.IsHovered ? GetValue(FillToken) : Brushes.Transparent;
                border = Brushes.Transparent; foreground = owner.IsChecked == true ? GetValue(LightToken) : GetValue(TextToken);
            }
            else if (variant == TagVariant.Solid) { background = border = accent; foreground = GetValue(LightToken); }
            else if (tone != TagTone.Default && accent is SolidColorBrush color)
            {
                foreground = accent;
                background = variant == TagVariant.Outlined ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(24, color.Color.R, color.Color.G, color.Color.B));
                border = new SolidColorBrush(Color.FromArgb(90, color.Color.R, color.Color.G, color.Color.B));
            }
            else if (variant == TagVariant.Outlined) background = Brushes.Transparent;
            if (!owner.IsEnabledEffective) { foreground = GetValue(DisabledToken); background = GetValue(FillToken); border = GetValue(BorderToken); }
            if (!_applied || !Equals(_lastForeground, foreground)) owner.SetValueFromProvider(DrawingContentControl.ForegroundProperty, foreground, BindableValuePriority.StyleTrigger, _appearance);
            if (!_applied || !Equals(_lastBackground, background)) owner.SetValueFromProvider(BackgroundProperty, background, BindableValuePriority.StyleTrigger, _appearance);
            if (!_applied || !Equals(_lastBorder, border)) owner.SetValueFromProvider(BorderBrushProperty, border, BindableValuePriority.StyleTrigger, _appearance);
            _lastForeground = foreground; _lastBackground = background; _lastBorder = border; _applied = true;
        }
        finally { _updating = false; }
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == TextToken || property == FillToken || property == BorderToken || property == DisabledToken || property == LightToken || property == PrimaryToken) Update(); }
    protected override Size MeasureOverride(Size constraint)
    {
        Connect(); double width = 0, height = 0;
        foreach (var child in Children) if (child.IsVisible) { child.Measure(Math.Max(0, constraint.Width - width), constraint.Height); if (width > 0) width += 4; width += child.DesiredSize.Width; height = Math.Max(height, child.DesiredSize.Height); }
        return new Size(width, height);
    }
    protected override void ArrangeOverride(Size size)
    {
        double x = 0;
        foreach (var child in Children) if (child.IsVisible) { if (x > 0) x += 4; child.Arrange(new Rect(x, 0, child.DesiredSize.Width, size.Height)); x += child.DesiredSize.Width; }
    }
    private void Disconnect()
    {
        if (_owner is { } owner)
        {
            owner.PropertyChanged -= Changed; owner.StyleChanged -= StateChanged;
            if (!owner.IsDisposed) { owner.ClearValueFromProvider(DrawingContentControl.ForegroundProperty, _appearance); owner.ClearValueFromProvider(BackgroundProperty, _appearance); owner.ClearValueFromProvider(BorderBrushProperty, _appearance); }
        }
        _owner = null;
        _applied = false;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}

public sealed class AntDesignTagGlyph : DrawingControl
{
    public static readonly BindableProperty<AntDesignTagGlyph, Brush?> ForegroundProperty = BindableProperty<AntDesignTagGlyph, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignTagGlyph, bool> IsCheckProperty = BindableProperty<AntDesignTagGlyph, bool>.Create(nameof(IsCheck), false, options: BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public bool IsCheck { get => GetValue(IsCheckProperty); set => SetValue(IsCheckProperty, value); }
    protected override void OnDraw(IDrawingContext context)
    {
        if (Foreground is not SolidColorBrush brush) return;
        var w = LayoutRect.Width; var h = LayoutRect.Height;
        if (IsCheck) { context.DrawLine(new Point(w * .15, h * .5), new Point(w * .4, h * .75), brush.Color, 1.5); context.DrawLine(new Point(w * .4, h * .75), new Point(w * .88, h * .22), brush.Color, 1.5); }
        else { context.DrawLine(new Point(w * .25, h * .25), new Point(w * .75, h * .75), brush.Color, 1); context.DrawLine(new Point(w * .75, h * .25), new Point(w * .25, h * .75), brush.Color, 1); }
    }
}
