using System.ComponentModel;
using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Template-owned button metrics and inline slot layout. No input or command behavior.</summary>
public sealed class AntDesignButtonContent : DrawingPanel, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignButtonContent);
    public static readonly BindableProperty<AntDesignButtonContent, ButtonSize> SizeProperty = BindableProperty<AntDesignButtonContent, ButtonSize>.Create(nameof(Size), ButtonSize.Medium);
    public static readonly BindableProperty<AntDesignButtonContent, ButtonShape> ShapeProperty = BindableProperty<AntDesignButtonContent, ButtonShape>.Create(nameof(Shape), ButtonShape.Default);
    public static readonly BindableProperty<AntDesignButtonContent, bool> IsBlockProperty = BindableProperty<AntDesignButtonContent, bool>.Create(nameof(IsBlock), false);
    public static readonly BindableProperty<AntDesignButtonContent, bool> IsIconOnlyProperty = BindableProperty<AntDesignButtonContent, bool>.Create(nameof(IsIconOnly), false);
    public static readonly BindableProperty<AntDesignButtonContent, bool> IsLoadingProperty = BindableProperty<AntDesignButtonContent, bool>.Create(nameof(IsLoading), false);
    public static readonly BindableProperty<AntDesignButtonContent, double> IconGapProperty = BindableProperty<AntDesignButtonContent, double>.Create(nameof(IconGap), 8d, options: BindablePropertyOptions.AffectsMeasure);
    public ButtonSize Size { get => GetValue(SizeProperty); set => SetValue(SizeProperty, value); }
    public ButtonShape Shape { get => GetValue(ShapeProperty); set => SetValue(ShapeProperty, value); }
    public bool IsBlock { get => GetValue(IsBlockProperty); set => SetValue(IsBlockProperty, value); }
    public bool IsIconOnly { get => GetValue(IsIconOnlyProperty); set => SetValue(IsIconOnlyProperty, value); }
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public double IconGap { get => GetValue(IconGapProperty); set => SetValue(IconGapProperty, value); }
    private readonly object _metrics = new();
    private DrawingContentControl? _owner;
    private DrawingElement? _left;
    private bool _updating, _unloaded, _metricsCurrent;
    private static readonly BindableProperty[] Metrics = { MinHeightProperty, FontSizeProperty, DrawingContentControl.PaddingProperty, CornerRadiusProperty, WidthProperty, HorizontalAlignmentProperty, VerticalAlignmentProperty };
    private static readonly BindableProperty<AntDesignButtonContent, double> FontMetricProperty = BindableProperty<AntDesignButtonContent, double>.Create("FontMetric", 14d);
    private static readonly BindableProperty<AntDesignButtonContent, double> HeightMetricProperty = BindableProperty<AntDesignButtonContent, double>.Create("HeightMetric", 32d);
    private static readonly BindableProperty<AntDesignButtonContent, double> PlatformMinimumProperty =
        BindableProperty<AntDesignButtonContent, double>.Create("PlatformMinimum", 0d);
    private static readonly BindableProperty<AntDesignButtonContent, double> MediumMinimumProperty =
        BindableProperty<AntDesignButtonContent, double>.Create("MediumMinimum", 32d);
    private static readonly AdaptiveValue<double> PlatformMinimum = new(() => 0d,
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.Android), DrawingStyleValueFactory.DynamicResource("antd.touch-target.android")),
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.IOS), DrawingStyleValueFactory.DynamicResource("antd.touch-target.ios")));
    private static readonly AdaptiveValue<double> MediumMinimum = new(DrawingStyleValueFactory.DynamicResource(AntDesignTokens.ControlHeight.Name),
        new AdaptiveCase<double>(new AdaptiveCondition(interaction: AdaptiveInteraction.Touch), DrawingStyleValueFactory.DynamicResource("antd.touch-target.coarse")));
    private static readonly BindableProperty<AntDesignButtonContent, double> SpacingMetricProperty = BindableProperty<AntDesignButtonContent, double>.Create("SpacingMetric", 8d);
    private static readonly BindableProperty<AntDesignButtonContent, Thickness> PaddingMetricProperty = BindableProperty<AntDesignButtonContent, Thickness>.Create("PaddingMetric", new Thickness(15, 0));
    private static readonly BindableProperty<AntDesignButtonContent, CornerRadius> RadiusMetricProperty = BindableProperty<AntDesignButtonContent, CornerRadius>.Create("RadiusMetric", new CornerRadius(6));

    public AntDesignButtonContent()
    {
        SetDynamicResource(FontMetricProperty, AntDesignTokens.FontSize.Name); SetDynamicResource(HeightMetricProperty, AntDesignTokens.ControlHeight.Name);
        SetDynamicResource(SpacingMetricProperty, AntDesignTokens.Spacing.Name); SetDynamicResource(PaddingMetricProperty, AntDesignTokens.ControlPadding.Name);
        SetDynamicResource(RadiusMetricProperty, AntDesignTokens.CornerRadius.Name);
        BindableValueSubscription.ApplyLocal(this, PlatformMinimumProperty, PlatformMinimum);
        BindableValueSubscription.ApplyLocal(this, MediumMinimumProperty, MediumMinimum);
        Loaded += (_, _) => { _unloaded = false; Connect(); };
        Unloaded += (_, _) => { _unloaded = true; Disconnect(); };
    }
    public override void OnAncestryChanged() { base.OnAncestryChanged(); Connect(); }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Connect(); }
    public override void OnTemplatedParentChanged(DrawingParentChangedEventArgs e) { base.OnTemplatedParentChanged(e); Connect(); }
    private void Connect()
    {
        // Metrics also apply before a scene is loaded; only animation parts require a live clock.
        var owner = !IsDisposed && !_unloaded ? DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingContentControl : null;
        if (!ReferenceEquals(owner, _owner))
        {
            Disconnect();
            _owner = owner;
            if (owner is not null) owner.PropertyChanged += OwnerPropertyChanged;
        }
        UpdateMetrics();
    }
    private void Set(BindableProperty property, object value, bool active = true)
    {
        if (active) _owner!.SetValueFromProvider(property, value, BindableValuePriority.ThemeTrigger, _metrics);
        else _owner!.ClearValueFromProvider(property, _metrics);
    }
    private void OwnerPropertyChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName == nameof(Height) && !_updating)
            UpdateMinimumHeight(GetValue(HeightMetricProperty) * (Size == ButtonSize.Small ? .75 : Size == ButtonSize.Large ? 1.25 : 1));
    }
    private void UpdateMinimumHeight(double side)
    {
        if (_owner is not { IsDisposed: false } owner) return;
        if (owner.Height >= 0 && !double.IsInfinity(owner.Height))
        {
            // An explicit height only competes with constraints supplied by the application.
            owner.ClearValueFromProvider(MinHeightProperty, _metrics);
            return;
        }
        var platformMinimum = GetValue(PlatformMinimumProperty);
        var isVariant = Size != ButtonSize.Medium;
        var height = Math.Max(platformMinimum, isVariant ? side : GetValue(MediumMinimumProperty));
        var priority = isVariant || platformMinimum > 0 ? BindableValuePriority.ThemeTrigger : BindableValuePriority.Theme;
        owner.SetValueFromProvider(MinHeightProperty, height, priority, _metrics, long.MinValue);
    }
    private void UpdateMetrics()
    {
        if (_updating || _metricsCurrent || _owner is null || IsDisposed) return;
        _updating = true;
        try
        {
            using var update = DrawingUpdates.Begin(_owner); using var styles = DrawingStyles.BeginUpdate();
            var side = GetValue(HeightMetricProperty) * (Size == ButtonSize.Small ? .75 : Size == ButtonSize.Large ? 1.25 : 1);
            UpdateMinimumHeight(side);
            // Preserve the standard template's previous fixed-height position in a tall slot.
            // A replacement template keeps the element's usual alignment and may stretch.
            _owner.SetValueFromProvider(VerticalAlignmentProperty, VerticalAlignment.Top,
                BindableValuePriority.Theme, _metrics, long.MinValue);
            Set(FontSizeProperty, GetValue(FontMetricProperty) * 16d / 14, Size == ButtonSize.Large);
            var padding = GetValue(PaddingMetricProperty); var padScale = IsIconOnly || Shape == ButtonShape.Circle ? 0 : Size == ButtonSize.Small ? 7d / 15 : 1;
            Set(DrawingContentControl.PaddingProperty, new Thickness(padding.Left * padScale, padding.Top, padding.Right * padScale, padding.Bottom), padScale != 1);
            var radius = GetValue(RadiusMetricProperty); var radiusScale = Size == ButtonSize.Small ? 2d / 3 : Size == ButtonSize.Large ? 4d / 3 : 1;
            Set(CornerRadiusProperty, Shape == ButtonShape.Square ? new CornerRadius(0) : Shape != ButtonShape.Default ? new CornerRadius(side / 2) :
                radius.Scale(radiusScale), Shape != ButtonShape.Default || Size != ButtonSize.Medium);
            Set(HorizontalAlignmentProperty, HorizontalAlignment.Stretch, IsBlock);
            if (IsIconOnly || Shape == ButtonShape.Circle) Set(WidthProperty, side);
            else _owner.ClearValueFromProvider(WidthProperty, _metrics);
            // The loading icon takes the leading icon's place, without reparenting user content.
            if (Children.Count > 1 && Children[1] is DrawingElement left)
            {
                _left = left;
                left.SetValueFromProvider(IsVisibleProperty, !IsLoading, BindableValuePriority.StyleTrigger, _metrics);
                _metricsCurrent = true;
            }
        }
        finally { _updating = false; }
    }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == SizeProperty || property == ShapeProperty || property == IsBlockProperty || property == IsIconOnlyProperty || property == IsLoadingProperty ||
            property == FontMetricProperty || property == HeightMetricProperty || property == PlatformMinimumProperty || property == MediumMinimumProperty || property == PaddingMetricProperty || property == RadiusMetricProperty || property == SpacingMetricProperty)
        { _metricsCurrent = false; UpdateMetrics(); InvalidateMeasure(); }
    }
    private static bool Participates(IDrawingElement child) => child.IsVisible &&
        (child is not DrawingContentPresenter presenter || presenter.Content is not null || presenter.ContentTemplate is not null);
    private double EffectiveGap => _owner is not null && _owner.GetValueSource(ButtonAssist.IconGapProperty) == ValueSource.Default ? GetValue(SpacingMetricProperty) : IconGap;
    protected override Size MeasureOverride(Size constraint)
    {
        UpdateMetrics(); double width = 0, height = 0; var count = 0;
        IDrawingElement? only = null;
        foreach (var child in Children)
        {
            if (!Participates(child)) continue;
            only = child;
            child.Measure(double.PositiveInfinity, constraint.Height);
            width += child.DesiredSize.Width; height = Math.Max(height, child.DesiredSize.Height); count++;
        }
        // A lone wrapping caption can use the entire inner width. Measure it at
        // that width before committing the row height, including on touch hosts.
        if (count == 1 && width > constraint.Width &&
            only is DrawingContentPresenter { PresentedContent: DrawingTextBlock { Wrapping: TextLayoutWrapping.Wrap } })
        {
            only.Measure(constraint.Width, constraint.Height);
            return only.DesiredSize;
        }
        return new Size(width + Math.Max(0, count - 1) * EffectiveGap, height);
    }
    protected override void ArrangeOverride(Size size)
    {
        var rtl = DrawingFlowLayout.IsRightToLeft(this); double x = rtl ? size.Width : 0;
        for (var index = 0; index < Children.Count; index++)
        {
            var child = Children[index];
            if (!Participates(child)) { child.Arrange(new Rect(0, 0, 0, 0)); continue; }
            var width = child.DesiredSize.Width;
            if (child is DrawingContentPresenter { PresentedContent: DrawingTextBlock { EffectiveTrimming: not TextLayoutTrimming.None } })
            {
                var remaining = rtl ? x : size.Width - x;
                for (var following = index + 1; following < Children.Count; following++)
                    if (Participates(Children[following])) remaining -= Children[following].DesiredSize.Width + EffectiveGap;
                width = Math.Min(width, Math.Max(0, remaining));
            }
            child.Arrange(new Rect(rtl ? x - width : x, 0, width, size.Height));
            x += (rtl ? -1 : 1) * (width + EffectiveGap);
        }
    }
    private void Disconnect()
    {
        using var styles = DrawingStyles.BeginUpdate();
        if (_owner is { } owner)
        {
            owner.PropertyChanged -= OwnerPropertyChanged;
            if (!owner.IsDisposed)
                foreach (var property in Metrics) owner.ClearValueFromProvider(property, _metrics);
        }
        if (_left is { IsDisposed: false }) _left.ClearValueFromProvider(IsVisibleProperty, _metrics);
        _owner = null; _left = null; _metricsCurrent = false;
    }
    protected override void OnDispose() { Disconnect(); base.OnDispose(); }
}
