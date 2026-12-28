using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-only outlined/filled node and clock-driven loading glyph.</summary>
public sealed class AntDesignTimelineIndicator : DrawingPanel, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignTimelineIndicator, Brush?> AccentBrushProperty = BindableProperty<AntDesignTimelineIndicator, Brush?>.Create(nameof(AccentBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    public static readonly BindableProperty<AntDesignTimelineIndicator, TimelineVariant> VariantProperty = BindableProperty<AntDesignTimelineIndicator, TimelineVariant>.Create(nameof(Variant), TimelineVariant.Outlined, options: BindablePropertyOptions.AffectsRender);
    public TimelineVariant Variant { get => GetValue(VariantProperty); set => SetValue(VariantProperty, value); }
    public static readonly BindableProperty<AntDesignTimelineIndicator, bool> IsLoadingProperty = BindableProperty<AntDesignTimelineIndicator, bool>.Create(nameof(IsLoading), false, options: BindablePropertyOptions.AffectsRender);
    public bool IsLoading { get => GetValue(IsLoadingProperty); set => SetValue(IsLoadingProperty, value); }
    public static readonly BindableProperty<AntDesignTimelineIndicator, object?> IconProperty = BindableProperty<AntDesignTimelineIndicator, object?>.Create(nameof(Icon), null, options: BindablePropertyOptions.AffectsMeasure);
    public object? Icon { get => GetValue(IconProperty); set => SetValue(IconProperty, value); }
    public static readonly BindableProperty<AntDesignTimelineIndicator, IDrawingDataTemplate?> IconTemplateProperty = BindableProperty<AntDesignTimelineIndicator, IDrawingDataTemplate?>.Create(nameof(IconTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public IDrawingDataTemplate? IconTemplate { get => GetValue(IconTemplateProperty); set => SetValue(IconTemplateProperty, value); }
    private readonly DrawingContentPresenter _content;
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private bool _unloaded;
    private double _phase;
    private DrawingPath? _arc;
    private (double X, double Y, double Phase)? _arcKey;
    public bool IsAnimating => _frames is not null;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override bool DrawOwnBackground => false;
    public AntDesignTimelineIndicator()
    {
        _content = new DrawingContentPresenter { Theme = null, IsHitTestVisible = false, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center };
        _content.SetBinding(DrawingContentPresenter.ForegroundProperty, new TypedBinding<AntDesignTimelineIndicator, Brush?>(this, static part => part.AccentBrush, nameof(AccentBrush)));
        Children.Add(_content);
        Loaded += (_, _) => { _unloaded = false; Synchronize(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Synchronize(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (_content is not null && (property == IconProperty || property == IconTemplateProperty || property == IsLoadingProperty))
        {
            if (Icon is null) { _content.ContentTemplate = null; _content.Content = null; }
            else { _content.Content = Icon; _content.ContentTemplate = IconTemplate; }
            _content.IsVisible = Icon is not null && !IsLoading;
        }
        if (property == IsLoadingProperty || property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty || property == IsVisibleProperty) Synchronize();
    }
    protected override Size MeasureOverride(Size constraint)
    { _content.Measure(constraint.Width, constraint.Height); return _content.DesiredSize; }
    protected override void ArrangeOverride(Size size) { _content.Arrange(new Rect(size)); Synchronize(); }
    private void Synchronize()
    {
        var clock = !IsDisposed && !_unloaded && IsLoading && IsVisible && IsMotionEnabled && LayoutRect.Width > 0 && LayoutRect.Height > 0 ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is not null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) _clock = null;
    }
    private bool Advance(TimeSpan delta)
    {
        if (!IsLoading || !IsMotionEnabled || !IsVisible || _unloaded || IsDisposed) { Stop(); return false; }
        _phase = (_phase + Math.Max(0, delta.TotalSeconds) % 1.2 / 1.2) % 1;
        InvalidateVisual(); return true;
    }
    private void Stop() { var frames = _frames; _frames = null; _clock = null; frames?.Dispose(); _phase = 0; if (!IsDisposed) InvalidateVisual(); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); Synchronize();
        if (AccentBrush is not SolidColorBrush brush || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        if (Icon is not null && !IsLoading) return;
        var x = LayoutRect.Width / 2; var y = LayoutRect.Height / 2;
        var diameter = Math.Min(IsLoading ? 14 : 10, Math.Min(LayoutRect.Width, LayoutRect.Height));
        if (diameter <= 2) return;
        var bounds = new Rect(x - diameter / 2 + 1, y - diameter / 2 + 1, diameter - 2, diameter - 2);
        var circle = DrawingRoundedRectangle.GetPath(bounds, new CornerRadius(diameter / 2));
        if (!IsLoading)
        { if (Variant == TimelineVariant.Filled) context.FillEllipse(new Rect(x - diameter / 2, y - diameter / 2, diameter, diameter), brush.Color); else context.StrokePath(circle, brush.Color, 2); return; }
        var color = brush.Color;
        context.StrokePath(circle, Color.FromArgb((byte)(color.A * .2), color.R, color.G, color.B), 2);
        var key = (x, y, _phase);
        if (_arcKey != key)
        {
            var radius = diameter / 2 - 1; var angle = _phase * Math.PI * 2 - Math.PI / 2;
            _arc = new DrawingPathBuilder().MoveTo(x + radius * Math.Cos(angle), y + radius * Math.Sin(angle)).ArcTo(x, y, radius, angle, Math.PI * 1.4).Build(); _arcKey = key;
        }
        context.StrokePath(_arc!, color, 2);
    }
    protected override void OnReleaseDrawingResources() { Stop(); _arc = null; _arcKey = null; base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); try { _content.Dispose(); } finally { base.OnDispose(); } }
}
