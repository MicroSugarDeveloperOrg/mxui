using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

public enum SoundWaveMode { Layered, Pulse, Ring }

/// <summary>A decorative waveform. It never opens an audio device or represents measured audio.</summary>
public class DrawingSoundWave : DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingSoundWave, SoundWaveMode> ModeProperty = BindableProperty<DrawingSoundWave, SoundWaveMode>.Create(nameof(Mode), SoundWaveMode.Layered,
        validateValue: static (_, v) => v >= SoundWaveMode.Layered && v <= SoundWaveMode.Ring, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, bool> IsPlayingProperty = BindableProperty<DrawingSoundWave, bool>.Create(nameof(IsPlaying), true);
    public static readonly BindableProperty<DrawingSoundWave, double> AmplitudeProperty = BindableProperty<DrawingSoundWave, double>.Create(nameof(Amplitude), .7d,
        validateValue: static (_, v) => Finite(v) && v >= 0 && v <= 1, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, double> SpeedProperty = BindableProperty<DrawingSoundWave, double>.Create(nameof(Speed), 1d,
        validateValue: static (_, v) => Finite(v) && v >= 0 && v <= 4, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, int> DetailProperty = BindableProperty<DrawingSoundWave, int>.Create(nameof(Detail), 96,
        validateValue: static (_, v) => v >= 24 && v <= 192, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, int> LineCountProperty = BindableProperty<DrawingSoundWave, int>.Create(nameof(LineCount), 10,
        validateValue: static (_, v) => v >= 1 && v <= 24, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, double> LineWidthProperty = BindableProperty<DrawingSoundWave, double>.Create(nameof(LineWidth), 1.25d,
        validateValue: static (_, v) => Finite(v) && v >= 0 && v <= 8, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, bool> HasGlowProperty = BindableProperty<DrawingSoundWave, bool>.Create(nameof(HasGlow), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingSoundWave, Brush?> AccentBrushProperty = BindableProperty<DrawingSoundWave, Brush?>.Create(nameof(AccentBrush), null,
        validateValue: static (_, v) => v is null or SolidColorBrush, options: BindablePropertyOptions.AffectsRender);
    public SoundWaveMode Mode { get => GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public bool IsPlaying { get => GetValue(IsPlayingProperty); set => SetValue(IsPlayingProperty, value); }
    public double Amplitude { get => GetValue(AmplitudeProperty); set => SetValue(AmplitudeProperty, value); }
    public double Speed { get => GetValue(SpeedProperty); set => SetValue(SpeedProperty, value); }
    public int Detail { get => GetValue(DetailProperty); set => SetValue(DetailProperty, value); }
    public int LineCount { get => GetValue(LineCountProperty); set => SetValue(LineCountProperty, value); }
    public double LineWidth { get => GetValue(LineWidthProperty); set => SetValue(LineWidthProperty, value); }
    public bool HasGlow { get => GetValue(HasGlowProperty); set => SetValue(HasGlowProperty, value); }
    public Brush? AccentBrush { get => GetValue(AccentBrushProperty); set => SetValue(AccentBrushProperty, value); }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
