using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Optional vector status part. Templates supply size, brushes and animation policy.</summary>
public class DrawingMessageIndicator : DrawingControl, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<DrawingMessageIndicator, MessageKind> KindProperty =
        BindableProperty<DrawingMessageIndicator, MessageKind>.Create(nameof(Kind), MessageKind.Information,
            validateValue: static (_, value) => value >= MessageKind.Information && value <= MessageKind.Loading,
            propertyChanged: static (part, _, _) => part.SynchronizeClock(), options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingMessageIndicator, Brush?> ForegroundProperty =
        BindableProperty<DrawingMessageIndicator, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingMessageIndicator, bool> IsAnimationEnabledProperty =
        BindableProperty<DrawingMessageIndicator, bool>.Create(nameof(IsAnimationEnabled), false,
            propertyChanged: static (part, _, _) => part.SynchronizeClock(), options: BindablePropertyOptions.AffectsRender);
    public MessageKind Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public bool IsAnimationEnabled { get => GetValue(IsAnimationEnabledProperty); set => SetValue(IsAnimationEnabledProperty, value); }
    public bool IsAnimationActive => _frames is not null;
    public CompositionContentRequirements CompositionRequirements => Kind == MessageKind.Loading && IsAnimationEnabled && IsMotionEnabled
        ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;
    protected override bool DrawOwnBackground => false;
    private IDisposable? _frames;
    private IDrawingFrameClock? _clock;
    private double _phase;
    private bool _unloaded;
    public DrawingMessageIndicator()
    {
        Loaded += (_, _) => { _unloaded = false; SynchronizeClock(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
    }
    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e) { base.OnVisualRootChanged(e); Stop(); SynchronizeClock(); }
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsVisibleProperty || (property == IsReducedMotionPreferredProperty || property == AreAnimationsEnabledProperty)) SynchronizeClock();
    }
    private void SynchronizeClock()
    {
        var clock = !IsDisposed && !_unloaded && IsVisible && Kind == MessageKind.Loading && IsAnimationEnabled && IsMotionEnabled
            ? VisualRoot as IDrawingFrameClock : null;
        if (ReferenceEquals(clock, _clock) && (clock is null || _frames is not null)) return;
        Stop(); _clock = clock;
        if (clock is null) return;
        IDisposable? frames;
        try { frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden); }
        catch { Stop(); throw; }
        if (!ReferenceEquals(_clock, clock)) { frames?.Dispose(); return; }
        _frames = frames;
    }
    private bool Advance(TimeSpan delta)
    {
        if (Kind != MessageKind.Loading || !IsAnimationEnabled || !IsMotionEnabled || IsDisposed) { Stop(); return false; }
        _phase = (_phase + Math.Max(0, delta.TotalSeconds) / .9) % 1; InvalidateVisual(); return true;
    }
    private void Stop() { var frames = _frames; _frames = null; _clock = null; _phase = 0; frames?.Dispose(); }
    protected override void OnDraw(IDrawingContext context)
    {
        SynchronizeClock();
        var diameter = Math.Min(LayoutRect.Width, LayoutRect.Height);
        if (diameter <= 0 || Background is not { } background) return;
        var x = (LayoutRect.Width - diameter) / 2; var y = (LayoutRect.Height - diameter) / 2;
        Point At(double px, double py) => new(x + px * diameter, y + py * diameter);
        if (Kind == MessageKind.Loading)
        {
            var arc = new DrawingPathBuilder();
            for (var i = 0; i <= 24; i++)
            {
                var angle = (_phase + i / 30d) * Math.PI * 2;
                var point = At(.5 + .4 * Math.Cos(angle), .5 + .4 * Math.Sin(angle));
                if (i == 0) arc.MoveTo(point.X, point.Y); else arc.LineTo(point.X, point.Y);
            }
            context.StrokePath(arc.Build(), DrawingBrushPainter.FallbackColor(background), Math.Max(1, diameter / 9)); return;
        }
        DrawingBrushPainter.FillEllipse(context, new Rect(x, y, diameter, diameter), background);
        if (Foreground is not { } foreground) return;
        var glyph = new DrawingPathBuilder();
        void Line(double a, double b, double c, double d) { var start = At(a, b); var end = At(c, d); glyph.MoveTo(start.X, start.Y).LineTo(end.X, end.Y); }
        if (Kind == MessageKind.Success) { Line(.25, .51, .43, .68); var end = At(.76, .33); glyph.LineTo(end.X, end.Y); }
        else if (Kind == MessageKind.Error) { Line(.33, .33, .67, .67); Line(.67, .33, .33, .67); }
        else
        {
            var warning = Kind == MessageKind.Warning;
            Line(.5, warning ? .25 : .43, .5, warning ? .57 : .75);
            var dot = At(.5, warning ? .75 : .25);
            DrawingBrushPainter.FillEllipse(context, new Rect(dot.X - diameter * .055, dot.Y - diameter * .055, diameter * .11, diameter * .11), foreground);
        }
        context.StrokePath(glyph.Build(), DrawingBrushPainter.FallbackColor(foreground), Math.Max(1, diameter / 10));
    }
    protected override void OnReleaseDrawingResources() { Stop(); base.OnReleaseDrawingResources(); }
    protected override void OnDispose() { Stop(); base.OnDispose(); }
}
