using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.DrawControls;

// Standard PlaceholderForeground (WatermarkForeground) under Mxui's TextBox name: null keeps the theme color.
public partial class DrawingComboBox
{
    public static readonly BindableProperty<DrawingComboBox, Brush?> PlaceholderBrushProperty =
        BindableProperty<DrawingComboBox, Brush?>.Create(nameof(PlaceholderBrush), null, options: BindablePropertyOptions.AffectsRender);
    /// <summary>Placeholder text brush; null uses the theme's placeholder color.</summary>
    public Brush? PlaceholderBrush { get => GetValue(PlaceholderBrushProperty); set => SetValue(PlaceholderBrushProperty, value); }
}
