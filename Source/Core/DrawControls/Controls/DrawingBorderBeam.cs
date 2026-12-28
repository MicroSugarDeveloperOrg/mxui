using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Content wrapper exposing border-beam parameters to independent third-party templates.</summary>
public class DrawingBorderBeam : DrawingContentControl, IDrawingBorderBeam
{
    public static readonly BindableProperty<DrawingBorderBeam, bool> IsBeamVisibleProperty =
        BindableProperty<DrawingBorderBeam, bool>.Create(nameof(IsBeamVisible), true, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, int> CountProperty =
        BindableProperty<DrawingBorderBeam, int>.Create(nameof(Count), 1,
            validateValue: static (_, value) => value > 0, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, TimeSpan> DurationProperty =
        BindableProperty<DrawingBorderBeam, TimeSpan>.Create(nameof(Duration), TimeSpan.FromSeconds(6),
            validateValue: static (_, value) => value > TimeSpan.Zero, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, double> BeamSizeProperty =
        BindableProperty<DrawingBorderBeam, double>.Create(nameof(BeamSize), 100d,
            validateValue: static (_, value) => Finite(value) && value > 0, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, double> LineWidthProperty =
        BindableProperty<DrawingBorderBeam, double>.Create(nameof(LineWidth), 1d,
            validateValue: static (_, value) => Finite(value) && value >= 0, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, double?> OutsetProperty =
        BindableProperty<DrawingBorderBeam, double?>.Create(nameof(Outset), null,
            validateValue: static (_, value) => value is null || Finite(value.Value) && value.Value >= 0,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, Brush?> BeamBrushProperty =
        BindableProperty<DrawingBorderBeam, Brush?>.Create(nameof(BeamBrush), null,
            validateValue: static (_, value) => value is null or SolidColorBrush or LinearGradientBrush,
            options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, double> GlowRadiusProperty =
        BindableProperty<DrawingBorderBeam, double>.Create(nameof(GlowRadius), 0d,
            validateValue: static (_, value) => value >= 0 && value <= 32, options: BindablePropertyOptions.AffectsRender);
    public static readonly BindableProperty<DrawingBorderBeam, bool> IsReversedProperty =
        BindableProperty<DrawingBorderBeam, bool>.Create(nameof(IsReversed), false, options: BindablePropertyOptions.AffectsRender);

    public bool IsBeamVisible { get => GetValue(IsBeamVisibleProperty); set => SetValue(IsBeamVisibleProperty, value); }
    public int Count { get => GetValue(CountProperty); set => SetValue(CountProperty, value); }
    public TimeSpan Duration { get => GetValue(DurationProperty); set => SetValue(DurationProperty, value); }
    public double BeamSize { get => GetValue(BeamSizeProperty); set => SetValue(BeamSizeProperty, value); }
    public double LineWidth { get => GetValue(LineWidthProperty); set => SetValue(LineWidthProperty, value); }
    public double? Outset { get => GetValue(OutsetProperty); set => SetValue(OutsetProperty, value); }
    public Brush? BeamBrush { get => GetValue(BeamBrushProperty); set => SetValue(BeamBrushProperty, value); }
    /// <summary>Maximum reach of the soft color inside the border, in logical units. Zero draws only the beam.</summary>
    public double GlowRadius { get => GetValue(GlowRadiusProperty); set => SetValue(GlowRadiusProperty, value); }
    public bool IsReversed { get => GetValue(IsReversedProperty); set => SetValue(IsReversedProperty, value); }
    private static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
