using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls.Styles;

/// <summary>Theme-owned decorative paths. Uses the normal scene clock, never a timer or audio service.</summary>
public sealed class AntDesignSoundWaveVisual : AntDesignLoadingVisual
{
    public static readonly BindableProperty<AntDesignSoundWaveVisual, SoundWaveMode> ModeProperty = BindableProperty<AntDesignSoundWaveVisual, SoundWaveMode>.Create(nameof(Mode), SoundWaveMode.Layered, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, double> AmplitudeProperty = BindableProperty<AntDesignSoundWaveVisual, double>.Create(nameof(Amplitude), .7d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, double> SpeedProperty = BindableProperty<AntDesignSoundWaveVisual, double>.Create(nameof(Speed), 1d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, int> DetailProperty = BindableProperty<AntDesignSoundWaveVisual, int>.Create(nameof(Detail), 96, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, int> LineCountProperty = BindableProperty<AntDesignSoundWaveVisual, int>.Create(nameof(LineCount), 10, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, double> LineWidthProperty = BindableProperty<AntDesignSoundWaveVisual, double>.Create(nameof(LineWidth), 1.25d, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, bool> HasGlowProperty = BindableProperty<AntDesignSoundWaveVisual, bool>.Create(nameof(HasGlow), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, Brush?> ForegroundProperty = BindableProperty<AntDesignSoundWaveVisual, Brush?>.Create(nameof(Foreground), null, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<AntDesignSoundWaveVisual, Brush?> AccentBrushProperty = BindableProperty<AntDesignSoundWaveVisual, Brush?>.Create(nameof(AccentBrush), null, options: BindablePropertyOptions.AffectsRender);
    public SoundWaveMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public double Amplitude { get => GetValue(AmplitudeProperty); set => SetValue(AmplitudeProperty, value); }
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }
    public int Detail { get => GetValue(DetailProperty); set => SetValue(DetailProperty, value); }
    public int LineCount { get => GetValue(LineCountProperty); set => SetValue(LineCountProperty, value); }
    public double LineWidth { get => GetValue(LineWidthProperty); set => SetValue(LineWidthProperty, value); }
    public bool HasGlow { get => GetValue(HasGlowProperty); set => SetValue(HasGlowProperty, value); }
    public Brush? Foreground { get => GetValue(ForegroundProperty); set => SetValue(ForegroundProperty, value); }
    public Brush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    protected override double Period => Speed > 0 ? 4 / Speed : 4;
    protected override bool CanAnimate => Speed > 0 && LineWidth > 0;
    protected override Type? LayoutInkBoundsOwner => typeof(AntDesignSoundWaveVisual);
    protected override void OnBindablePropertyValueChanged(BindableProperty property, object? oldValue, object? newValue)
    { base.OnBindablePropertyValueChanged(property, oldValue, newValue); if (property == SpeedProperty || property == LineWidthProperty) SynchronizeMotion(); }
    protected override void OnDraw(IDrawingContext context)
    {
        base.OnDraw(context);
        if (Foreground is not SolidColorBrush primary || LineWidth <= 0) return;
        var width = LayoutRect.Width; var height = LayoutRect.Height;
        if (width <= 0 || height <= 0 || double.IsInfinity(width) || double.IsInfinity(height)) return;
        var accent = (AccentBrush as SolidColorBrush)?.Color ?? primary.Color;
        var detail = Math.Max(24, Math.Min(192, Detail)); var amplitude = Math.Max(0, Math.Min(1, Amplitude));
        var angle = Phase * Math.PI * 2;
        using var clip = context.Save(); context.ClipRectangle(new Rect(0, 0, width, height));
        if (Mode == SoundWaveMode.Ring)
        {
            var diameter = Math.Min(width, height); var radius = diameter * .34; var cx = width / 2; var cy = height / 2;
            var path = new DrawingPathBuilder();
            for (var i = 0; i <= detail; i++)
            {
                var a = i * Math.PI * 2 / detail;
                var r = radius + diameter * .045 * amplitude * (Math.Sin(a * 4 - angle) + .4 * Math.Sin(a * 9 + angle));
                Point(path, i, cx + r * Math.Cos(a), cy + r * Math.Sin(a));
            }
            Stroke(context, path.Build(), primary.Color);
            for (var i = 0; i < detail; i++)
            {
                var a = i * Math.PI * 2 / detail; var color = Mix(primary.Color, accent, .5 - .5 * Math.Cos(a));
                var size = Math.Max(1, diameter * .009) * (1 + amplitude * (.5 + .5 * Math.Sin(a * 3 - angle)));
                var x = cx + diameter * .445 * Math.Cos(a); var y = cy + diameter * .445 * Math.Sin(a);
                if (HasGlow) context.FillEllipse(new Rect(x - size * 2, y - size * 2, size * 4, size * 4), Alpha(color, .08));
                context.FillEllipse(new Rect(x - size, y - size, size * 2, size * 2), Alpha(color, .65 + .35 * Math.Cos(a - angle)));
            }
            return;
        }
        var lines = Mode == SoundWaveMode.Layered ? Math.Max(1, Math.Min(24, LineCount)) : 16;
        for (var line = 0; line < lines; line++)
        {
            var path = new DrawingPathBuilder(); var part = (line + 1d) / lines;
            var start = Mode == SoundWaveMode.Pulse ? line * detail / lines : 0;
            var end = Mode == SoundWaveMode.Pulse ? (line + 1) * detail / lines : detail;
            for (var i = start; i <= end; i++)
            {
                var t = i / (double)detail; double wave;
                if (Mode == SoundWaveMode.Pulse)
                { var d = t - ((Phase + .35) % 1); d -= Math.Round(d); wave = Math.Sin(d * Math.PI * 52) * Math.Exp(-d * d * 400); }
                else wave = (Math.Sin(t * Math.PI * 4 - angle + line * .24) * Math.Exp(-Math.Pow(t - .34, 2) * 42)
                    + .5 * Math.Sin(t * Math.PI * 6 + angle + line * .16) * Math.Exp(-Math.Pow(t - .73, 2) * 70)) * part;
                Point(path, i - start, t * Math.Max(0, width - LineWidth * 4) + LineWidth * 2, height / 2 + wave * amplitude * height * .3);
            }
            Stroke(context, path.Build(), Mix(primary.Color, accent, part));
        }
    }
    private static void Point(DrawingPathBuilder path, int index, double x, double y) { if (index == 0) path.MoveTo(x, y); else path.LineTo(x, y); }
    private void Stroke(IDrawingContext context, DrawingPath path, Color color)
    {
        if (HasGlow) { context.StrokePath(path, Alpha(color, .035), LineWidth * 7); context.StrokePath(path, Alpha(color, .12), LineWidth * 3); }
        context.StrokePath(path, color, LineWidth);
    }
    private static Color Alpha(Color color, double value) => Color.FromArgb((byte)Math.Round(color.A * value), color.R, color.G, color.B);
    private static Color Mix(Color a, Color b, double t) => Color.FromArgb((byte)(a.A + (b.A - a.A) * t), (byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
