using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ProgressBar.Percentage: the progress as 0..100 (read-only, follows Value / Minimum / Maximum).
public partial class DrawingProgressBar
{
    private static readonly BindablePropertyKey<DrawingProgressBar, double> PercentageKey =
        BindableProperty<DrawingProgressBar, double>.CreateReadOnly(nameof(Percentage), 0d);
    public static readonly BindableProperty<DrawingProgressBar, double> PercentageProperty = PercentageKey.BindableProperty;
    /// <summary>Progress in percent (0..100) of the Minimum..Maximum range.</summary>
    public double Percentage => GetValue(PercentageProperty);
}
