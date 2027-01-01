using System.ComponentModel;
using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Intrinsic inline template size, with overlapping chrome and focus visuals arranged to the final owner slot.</summary>
public sealed class AntDesignInlineLayout : DrawingPanel, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignInlineLayout);
    private static readonly BindableProperty<AntDesignInlineLayout, double> PlatformMinimumProperty =
        BindableProperty<AntDesignInlineLayout, double>.Create("InlinePlatformMinimum", 0d,
            propertyChanged: static (panel, _, _) => panel.OnTouchMetricChanged(), options: BindablePropertyOptions.AffectsMeasure);
    private static readonly AdaptiveValue<double> PlatformMinimum = new(() => 0d,
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.Android), DrawingStyleValueFactory.DynamicResource("antd.touch-target.android")),
        new AdaptiveCase<double>(new AdaptiveCondition(platform: AdaptivePlatform.IOS), DrawingStyleValueFactory.DynamicResource("antd.touch-target.ios")));
    private static readonly BindableProperty<AntDesignInlineLayout, double> ControlHeightMetricProperty =
        BindableProperty<AntDesignInlineLayout, double>.Create("InlineControlHeightMetric", 32d,
            propertyChanged: static (panel, _, _) => panel.OnTouchMetricChanged(), options: BindablePropertyOptions.AffectsMeasure);

    private readonly object _touchAppearance = new();
    private DrawingElement? _touchOwner;
    private DrawingSegmented? _touchSegmented;
    private bool _touchSubscribed, _unloaded;

    public AntDesignInlineLayout()
    {
        Loaded += (_, _) => { _unloaded = false; ConnectTouchMinHeight(); };
        Unloaded += (_, _) => { _unloaded = true; DisconnectTouchMinHeight(); };
    }

    private static DrawingSegmented? FindSegmented(DrawingElement element)
    {
        for (var node = element.VisualParent ?? element.LogicalParent; node is not null; node = node.VisualParent ?? node.LogicalParent)
            if (node is DrawingSegmented segmented) return segmented;
        return null;
    }

    private static bool HasExplicitHeight(DrawingElement? element)
        => element is not null && element.Height >= 0 && !double.IsInfinity(element.Height);

    private void EnsureTouchSubscriptions()
    {
        if (_touchSubscribed) return;
        _touchSubscribed = true;
        SetDynamicResource(ControlHeightMetricProperty, AntDesignTokens.ControlHeight.Name);
        BindableValueSubscription.ApplyLocal(this, PlatformMinimumProperty, PlatformMinimum);
    }

    private void ConnectTouchMinHeight()
    {
        var candidate = IsDisposed || _unloaded ? null : DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) as DrawingElement;
        var owner = candidate is DrawingButtonSpinner or DrawingSegmentedItem ? candidate : null;
        var segmented = owner is DrawingSegmentedItem segItem ? FindSegmented(segItem) : null;
        if (owner is not null) EnsureTouchSubscriptions();
        if (!ReferenceEquals(owner, _touchOwner) || !ReferenceEquals(segmented, _touchSegmented))
        {
            DisconnectTouchMinHeight();
            _touchOwner = owner;
            _touchSegmented = segmented;
            if (owner is not null) owner.PropertyChanged += TouchOwnerChanged;
            if (segmented is not null) segmented.PropertyChanged += TouchSegmentedChanged;
        }
        UpdateTouchMinHeight();
    }

    private void TouchOwnerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Height) or nameof(DrawingSegmentedItem.Size))
        { UpdateTouchMinHeight(); InvalidateMeasure(); }
    }

    private void TouchSegmentedChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(Height) or nameof(DrawingSegmented.Size))
        { UpdateTouchMinHeight(); InvalidateMeasure(); }
    }

    private void OnTouchMetricChanged()
    {
        if (_touchOwner is not null)
        { UpdateTouchMinHeight(); InvalidateMeasure(); }
    }

    private void UpdateTouchMinHeight()
    {
        if (_touchOwner is not { IsDisposed: false } owner) return;
        var platformMin = GetValue(PlatformMinimumProperty);
        var explicitHeight = owner is DrawingSegmentedItem segItem
            ? HasExplicitHeight(segItem) || HasExplicitHeight(_touchSegmented)
            : HasExplicitHeight(owner);
        if (platformMin <= 0 || explicitHeight)
        {
            owner.ClearValueFromProvider(MinHeightProperty, _touchAppearance);
            return;
        }
        var baseMin = owner is DrawingSegmentedItem item
            ? item.Size == SegmentedSize.Small ? 20d : item.Size == SegmentedSize.Large ? 36d : 28d
            : GetValue(ControlHeightMetricProperty);
        owner.SetValueFromProvider(MinHeightProperty, Math.Max(platformMin, baseMin), BindableValuePriority.ThemeTrigger, _touchAppearance, long.MaxValue);
    }

    private void DisconnectTouchMinHeight()
    {
        if (_touchOwner is { } owner)
        {
            owner.PropertyChanged -= TouchOwnerChanged;
            if (!owner.IsDisposed) owner.ClearValueFromProvider(MinHeightProperty, _touchAppearance);
        }
        if (_touchSegmented is { } segmented) segmented.PropertyChanged -= TouchSegmentedChanged;
        _touchOwner = null;
        _touchSegmented = null;
    }

    protected override Size MeasureOverride(Size constraint)
    {
        ConnectTouchMinHeight();
        var childWidth = _touchOwner is not null ? constraint.Width : double.PositiveInfinity;
        double width = 0, height = 0;
        foreach (var child in Children)
        {
            child.Measure(childWidth, constraint.Height);
            width = Math.Max(width, child.DesiredSize.Width); height = Math.Max(height, child.DesiredSize.Height);
        }
        return new Size(Math.Min(constraint.Width, width), Math.Min(constraint.Height, height));
    }
    protected override void ArrangeOverride(Size size)
    { foreach (var child in Children) child.Arrange(new Rect(0, 0, size.Width, size.Height)); }
}
