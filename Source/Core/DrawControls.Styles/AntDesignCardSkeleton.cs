using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;
/// <summary>Theme-only loading placeholder using the shared scene clock and motion policy.</summary>
public sealed class AntDesignCardSkeleton : DrawingControl, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<AntDesignCardSkeleton, Brush?> FillBrushProperty = BindableProperty<AntDesignCardSkeleton, Brush?>.Create(nameof(FillBrush), null, options: BindablePropertyOptions.AffectsRender);
    public Brush? FillBrush { get => GetValue(FillBrushProperty); set => SetValue(FillBrushProperty, value); }
    private IDisposable? _frames; private IDrawingFrameClock? _clock; private bool _unloaded; private double _phase;
    public bool IsAnimating => _frames is not null;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignCardSkeleton);
    public AntDesignCardSkeleton()
    { Loaded += (_, _) => { _unloaded = false; Synchronize(); }; Unloaded += (_, _) => { _unloaded = true; Stop(); }; }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Synchronize(); }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); Synchronize(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == IsVisibleProperty || property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) Synchronize(); }
    private void Synchronize()
    {
        var clock = !IsDisposed && !_unloaded && IsVisible && IsMotionEnabled && LayoutRect.Width > 0 && LayoutRect.Height > 0 ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is not null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) _clock = null;
    }
    private bool Advance(TimeSpan delta)
    { if (!IsVisible || !IsMotionEnabled || _unloaded || IsDisposed) { Stop(); return false; } _phase = (_phase + Math.Max(0, delta.TotalSeconds) % 1.6 / 1.6) % 1; InvalidateVisual(); return true; }
    private void Stop() { var frames = _frames; _frames = null; _clock = null; frames?.Dispose(); _phase = 0; if (!IsDisposed) InvalidateVisual(); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); Synchronize();
        if (FillBrush is not SolidColorBrush brush || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        var source = brush.Color; var alpha = IsAnimating ? .55 + .45 * Math.Pow(Math.Sin(Math.PI * _phase), 2) : .75;
        var color = Color.FromArgb((byte)Math.Round(source.A * alpha), source.R, source.G, source.B);
        for (var line = 0; line < 4; line++)
        {
            var y = line * 28d; var height = Math.Min(16, LayoutRect.Height - y); if (height <= 0) break;
            var width = LayoutRect.Width * (line == 0 ? .4 : line == 3 ? .65 : 1);
            context.FillPath(DrawingRoundedRectangle.GetPath(new Rect(0, y, width, height), new CornerRadius(4)), color);
        }
    }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
