using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard PlaceholderForeground (WatermarkForeground) for date / time / range / color pickers.
public partial class DrawingPickerBase
{
    public static readonly BindableProperty<DrawingPickerBase, Brush?> PlaceholderBrushProperty =
        BindableProperty<DrawingPickerBase, Brush?>.Create(nameof(PlaceholderBrush), null, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Placeholder text brush (the theme supplies the default).</summary>
    public Brush? PlaceholderBrush { get => GetValue(PlaceholderBrushProperty); set => SetValue(PlaceholderBrushProperty, value); }
}
