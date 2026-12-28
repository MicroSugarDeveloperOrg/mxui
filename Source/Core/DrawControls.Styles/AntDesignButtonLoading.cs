using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Vector loading glyph. Rotation uses the scene clock and honors inherited motion preferences.</summary>
public sealed class AntDesignButtonLoading : DrawingControl, ICompositionContentRequirementsProvider, IDrawingInputPolicyTracking
{
    public Type InputPolicyStateOwner => typeof(AntDesignButtonLoading);
    public static readonly MicroSugar.Mxui.Data.BindableProperty<AntDesignButtonLoading, Brush?> ForegroundProperty =
        MicroSugar.Mxui.Data.BindableProperty<AntDesignButtonLoading, Brush?>.Create(nameof(Foreground), null,
            options: MicroSugar.Mxui.Data.BindablePropertyOptions.AffectsRender);
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private bool _unloaded;
    private double _phase;
    public bool IsAnimating => _frames is not null;
    public CompositionContentRequirements CompositionRequirements => IsAnimating ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignButtonLoading);
    public AntDesignButtonLoading()
    {
        Loaded += (_, _) => { _unloaded = false; Synchronize(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Synchronize(); }
    protected override void ArrangeOverride(Size size) { base.ArrangeOverride(size); Synchronize(); }
    protected override void OnBindablePropertyValueChanged(MicroSugar.Mxui.Data.BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsVisibleProperty || property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty) Synchronize();
    }
    private void Synchronize()
    {
        var clock = !IsDisposed && !_unloaded && IsVisible && IsMotionEnabled && LayoutRect.Width > 0 && LayoutRect.Height > 0 ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is not null) _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
        if (_frames is null) _clock = null;
    }
    private bool Advance(TimeSpan delta)
    {
        if (!IsVisible || !IsMotionEnabled || _unloaded || IsDisposed) { Stop(); return false; }
        _phase = (_phase + Math.Max(0, delta.TotalSeconds) % 1) % 1; InvalidateVisual(); return true;
    }
    private void Stop() { var frames = _frames; _frames = null; _clock = null; frames?.Dispose(); _phase = 0; if (!IsDisposed) InvalidateVisual(); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context); Synchronize();
        if (Foreground is not SolidColorBrush brush || LayoutRect.Width <= 0 || LayoutRect.Height <= 0) return;
        var radius = Math.Max(0, Math.Min(LayoutRect.Width, LayoutRect.Height) / 2 - 1.5);
        var cx = LayoutRect.Width / 2; var cy = LayoutRect.Height / 2;
        for (var i = 0; i < 32; i++)
        {
            var a = (_phase * 360 + i * 270d / 32) * Math.PI / 180;
            var b = (_phase * 360 + (i + 1) * 270d / 32) * Math.PI / 180;
            context.DrawLine(new Point(cx + radius * Math.Cos(a), cy + radius * Math.Sin(a)), new Point(cx + radius * Math.Cos(b), cy + radius * Math.Sin(b)), brush.Color, 1.5);
        }
    }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
