using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard PlaceholderForeground (WatermarkForeground) for NumericUpDown.
public partial class DrawingNumericUpDown
{
    public static readonly BindableProperty<DrawingNumericUpDown, Brush?> PlaceholderBrushProperty =
        BindableProperty<DrawingNumericUpDown, Brush?>.Create(nameof(PlaceholderBrush), null, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Placeholder text brush (the theme supplies the default).</summary>
    public Brush? PlaceholderBrush { get => GetValue(PlaceholderBrushProperty); set => SetValue(PlaceholderBrushProperty, value); }
}
