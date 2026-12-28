using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>A decorative particle indicator with paced motion and a static reduced-motion presentation.</summary>
public sealed class DrawingThinkingOrb : DrawingControl, IDrawingSemanticElement, ICompositionContentRequirementsProvider
{
    public static readonly BindableProperty<DrawingThinkingOrb, ThinkingOrbDesign> DesignProperty =
        BindableProperty<DrawingThinkingOrb, ThinkingOrbDesign>.Create(nameof(Design), ThinkingOrbDesign.Working,
            validateValue: static (_, value) => value is >= ThinkingOrbDesign.Working and <= ThinkingOrbDesign.Shaping,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingThinkingOrb, ThinkingOrbSize> OrbSizeProperty =
        BindableProperty<DrawingThinkingOrb, ThinkingOrbSize>.Create(nameof(OrbSize), ThinkingOrbSize.Regular,
            validateValue: static (_, value) => value is ThinkingOrbSize.Regular or ThinkingOrbSize.Small,
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingThinkingOrb, double?> DiameterProperty =
        BindableProperty<DrawingThinkingOrb, double?>.Create(nameof(Diameter), null,
            validateValue: static (_, value) => value is null || (value > 0 && DrawingRangeBase.Finite(value.Value)),
            options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingThinkingOrb, bool> IsPlayingProperty =
        BindableProperty<DrawingThinkingOrb, bool>.Create(nameof(IsPlaying), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingThinkingOrb, string?> AutomationNameProperty =
        BindableProperty<DrawingThinkingOrb, string?>.Create(nameof(AutomationName), null, options: BindablePropertyOptions.AffectsRender);

    public ThinkingOrbDesign Design { get => GetValue(DesignProperty); set => SetValue(DesignProperty, value); }
    public ThinkingOrbSize OrbSize { get => GetValue(OrbSizeProperty); set => SetValue(OrbSizeProperty, value); }
    /// <summary>Overrides the preset's logical size while preserving its particle profile.</summary>
    public double? Diameter { get => GetValue(DiameterProperty); set => SetValue(DiameterProperty, value); }
    /// <summary>Pausing holds the current pose. Resuming continues from that pose.</summary>
    public bool IsPlaying { get => GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }
    public string? AutomationName { get => GetValue(AutomationNameProperty); set => SetValue(AutomationNameProperty, value); }

    DrawingSemanticRole IDrawingSemanticElement.SemanticRole => DrawingSemanticRole.Image;
    string? IDrawingSemanticElement.SemanticName => AutomationName ?? Design.ToString();
    bool IDrawingSemanticElement.IsSemanticEnabled => IsInputEnabled;
    bool IDrawingSemanticElement.InvokeSemantic() => false;

    public CompositionContentRequirements CompositionRequirements =>
        _frames is not null ? CompositionContentRequirements.PerFramePainting : CompositionContentRequirements.None;

    private readonly ThinkingOrbGeometry _geometry = new();
    private IDisposable? _frames;
    private Rect? _viewport;
    private bool _unloaded;
    private double _elapsed;

    static DrawingThinkingOrb() => IsHitTestVisibleProperty.OverrideMetadata<DrawingThinkingOrb, bool>(false);

    public DrawingThinkingOrb()
    {
        Loaded += (_, _) => { _unloaded = false; SynchronizeMotion(); };
        Unloaded += (_, _) => { _unloaded = true; Stop(); };
        EffectiveViewportChanged += (_, args) => { _viewport = args.EffectiveViewport; SynchronizeMotion(); };
    }

    protected override bool DrawOwnBackground => false;

    protected override Size MeasureOverride(Size constraint)
    {
        var side = Diameter ?? ThinkingOrbPreset.For(Design, OrbSize).Side;
        return new Size(Math.Min(side, constraint.Width), Math.Min(side, constraint.Height));
    }

    protected override void ArrangeOverride(Size size)
    {
        base.ArrangeOverride(size);
        SynchronizeMotion();
    }

    public override void OnVisualRootChanged(DrawingRootChangedEventArgs e)
    {
        Stop();
        _viewport = null;
        base.OnVisualRootChanged(e);
        SynchronizeMotion();
    }

    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    {
        base.OnBindablePropertyValueChanged(property, oldValue, newValue);
        if (property == IsPlayingProperty || property == IsVisibleProperty ||
            property == AreAnimationsEnabledProperty || property == IsReducedMotionPreferredProperty)
            SynchronizeMotion();
    }

    private void SynchronizeMotion()
    {
        var width = LayoutRect.Width;
        var height = LayoutRect.Height;
        var inViewport = VisualRoot is not DrawingScene ||
            _viewport is { Width: > 0, Height: > 0 } viewport &&
            viewport.X < width && viewport.Y < height &&
            viewport.X + viewport.Width > 0 && viewport.Y + viewport.Height > 0;
        if (IsDisposed || _unloaded || !IsVisible || !IsPlaying || !IsMotionEnabled ||
            width <= 0 || height <= 0 || !inViewport)
        {
            Stop();
            return;
        }

        if (_frames is null && VisualRoot is IDrawingFrameClock clock)
            _frames = clock.SubscribeFrames(this, Advance, Stop, DrawingFrameOptions.CancelWhenHidden);
    }

    private bool Advance(TimeSpan delta)
    {
        if (_frames is null) return false;
        RenderPerformanceDiagnostics.Count("Scene.ThinkingOrb.Animate", nameof(DrawingThinkingOrb));
        _elapsed += delta.TotalSeconds;
        InvalidateAppearanceVisual(boundsInvariant: true);
        return true;
    }

    private void Stop()
    {
        var frames = _frames;
        _frames = null;
        frames?.Dispose();
    }

    protected override void OnReleaseDrawingResources()
    {
        Stop();
        base.OnReleaseDrawingResources();
    }

    protected override void OnDispose()
    {
        Stop();
        base.OnDispose();
    }

    protected override void OnDraw(IDrawingContext context)
    {
        var preset = ThinkingOrbPreset.For(Design, OrbSize);
        double side = Math.Min(Math.Min(LayoutRect.Width, LayoutRect.Height), Diameter ?? preset.Side);
        if (side <= 0) return;

        SynchronizeMotion();
        using var measurement = RenderPerformanceDiagnostics.Begin("Scene.ThinkingOrb.Draw", nameof(DrawingThinkingOrb));
        _geometry.Build(Design, OrbSize, IsMotionEnabled ? _elapsed * preset.Speed : .6);
        double scale = side / preset.Side;
        double x = (LayoutRect.Width - side) / 2;
        double y = (LayoutRect.Height - side) / 2;
        bool dark = ActualThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark);
        var lines = _geometry.Lines;
        for (int i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            context.DrawLine(new Point(x + line.X1 * scale, y + line.Y1 * scale),
                new Point(x + line.X2 * scale, y + line.Y2 * scale), Ink(line.White, line.Alpha, dark), line.Width * scale);
        }

        var dots = _geometry.Dots;
        for (int i = 0; i < dots.Count; i++)
        {
            var dot = dots[i];
            double radius = dot.Radius * scale;
            context.FillEllipse(new Rect(x + dot.X * scale - radius, y + dot.Y * scale - radius, 2 * radius, 2 * radius),
                Ink(dot.White, dot.Alpha, dark));
        }
    }

    private static Color Ink(double white, double alpha, bool dark)
    {
        byte shade = Channel(dark ? 1 - white : white);
        return Color.FromArgb(Channel(alpha), shade, shade, shade);
    }

    private static byte Channel(double value) => (byte)(Math.Min(1, Math.Max(0, value)) * 255 + .5);
}
