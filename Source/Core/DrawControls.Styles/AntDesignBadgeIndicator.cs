using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Template-owned processing pulse and vector ribbon fold; uses the host frame clock.</summary>
public sealed class AntDesignBadgeIndicator : DrawingContentPresenter, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignBadgeIndicator, bool> IsProcessingProperty =
        BindableProperty<AntDesignBadgeIndicator, bool>.Create(nameof(IsProcessing), false,
            propertyChanged: static (part, _, _) => part.SynchronizeClock(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBadgeIndicator, bool> IsRibbonProperty =
        BindableProperty<AntDesignBadgeIndicator, bool>.Create(nameof(IsRibbon), false, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBadgeIndicator, Brush?> OutlineBrushProperty =
        BindableProperty<AntDesignBadgeIndicator, Brush?>.Create(nameof(OutlineBrush), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignBadgeIndicator, Thickness> OutlineThicknessProperty =
        BindableProperty<AntDesignBadgeIndicator, Thickness>.Create(nameof(OutlineThickness), Thickness.Zero,
            validateValue: static (_, value) => IsValidSide(value.Left) && IsValidSide(value.Top) && IsValidSide(value.Right) && IsValidSide(value.Bottom), options: BindablePropertyOptions.AffectsRender);
    public bool IsProcessing { get => GetValue(IsProcessingProperty); set => SetValue(IsProcessingProperty, value); }
    public bool IsRibbon { get => GetValue(IsRibbonProperty); set => SetValue(IsRibbonProperty, value); }
    public Brush? OutlineBrush { get => GetValue(OutlineBrushProperty); set => SetValue(OutlineBrushProperty, value); }
    public Thickness OutlineThickness { get => GetValue(OutlineThicknessProperty); set => SetValue(OutlineThicknessProperty, value); }
    private static bool IsValidSide(double value) => value >= 0 && !double.IsInfinity(value) && !double.IsNaN(value);
    public bool IsPulseActive => _frames is not null;
    public CompositionContentRequirements CompositionRequirements => IsProcessing && IsMotionEnabled
        ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private double _phase;
    private bool _unloaded;
    protected override CornerRadius ChromeCornerRadius
    {
        get
        {
            var corners = base.ChromeCornerRadius;
            if (!IsRibbon || DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is not IDrawingBadgeRibbon ribbon) return corners;
            var left = (ribbon.Placement == BadgeRibbonPlacement.Start) != DrawingFlowLayout.IsRightToLeft(this);
            return AntDesignCornerGeometry.Keep(corners, true, true, left, !left);
        }
    }
    public AntDesignBadgeIndicator()
    {
        Loaded += (_, _) => { _unloaded = false; SynchronizeClock(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    { base.OnVisualRootChanged(e); Stop(); SynchronizeClock(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if ((property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty) || property == IsVisibleProperty) SynchronizeClock();
        if (property == OutlineThicknessProperty || property == IsRibbonProperty) UpdateInkBounds();
    }
    private void SynchronizeClock()
    {
        var clock = !IsDisposed && !_unloaded && IsVisible && IsProcessing && IsMotionEnabled
            ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is null) return;
        _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
    }
    private bool Advance(TimeSpan delta)
    {
        if (IsDisposed || !IsProcessing || !IsMotionEnabled) { Stop(); return false; }
        _phase = (_phase + Math.Max(0, delta.TotalSeconds)) % 1;
        InvalidateVisual(); return true;
    }
    private void Stop()
    { var frames = _frames; _frames = null; _clock = null; _phase = 0; frames?.Dispose(); }
    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        UpdateInkBounds();
    }
    private void UpdateInkBounds()
    {
        var spread = Math.Max(5, OutlineThickness.Max);
        LocalInkBounds = new Rect(-spread, -spread, LayoutRect.Width + 2 * spread, LayoutRect.Height + spread + (IsRibbon ? Math.Max(8, spread) : spread));
    }
    protected override void OnDraw(IDrawingContext context)
    {
        SynchronizeClock(); base.OnDraw(context);
        var outlineWidth = OutlineThickness.Max;
        if (OutlineBrush is SolidColorBrush outline && outlineWidth > 0)
        {
            var half = outlineWidth / 2;
            var chrome = ChromeCornerRadius;
            var corners = chrome.Deflate(-half);
            context.StrokePath(DrawingRoundedRectangle.GetPath(new Rect(-half, -half,
                LayoutRect.Width + outlineWidth, LayoutRect.Height + outlineWidth), corners), outline.Color, outlineWidth);
        }
        if (IsRibbon && Background is { } ribbonBrush && DrawingTree.ResolveSource(this, DrawingSourceReference.TemplatedParent) is IDrawingBadgeRibbon ribbon)
        {
            var left = (ribbon.Placement == BadgeRibbonPlacement.Start) != DrawingFlowLayout.IsRightToLeft(this);
            var x = left ? 0 : LayoutRect.Width; var y = LayoutRect.Height;
            var fold = new DrawingPathBuilder().MoveTo(x, y).LineTo(x, y + 8).LineTo(x + (left ? 8 : -8), y).Close().Build();
            var bounds = new Rect(left ? 0 : x - 8, y, 8, 8);
            if (ribbonBrush is SolidColorBrush solidRibbon) context.FillPath(fold, solidRibbon.Color);
            else if (context is IBrushDrawingContext brushes) brushes.FillPath(fold, bounds, ribbonBrush);
            context.FillPath(fold, Color.FromArgb(64, 0, 0, 0));
        }
        if (_frames is null || Background is not SolidColorBrush solid) return;
        var spread = _phase * 4; var color = solid.Color;
        color = Color.FromArgb((byte)(color.A * (1 - _phase) * .5), color.R, color.G, color.B);
        context.StrokePath(new DrawingPathBuilder().AddEllipse(
            new Rect(-spread, -spread, LayoutRect.Width + 2 * spread, LayoutRect.Height + 2 * spread)).Build(), color, 1);
    }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
