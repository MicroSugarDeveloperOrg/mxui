using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.DrawControls;

public partial class DrawingImageView
{
    /// <summary>Optional image-only color adjustment. Generic Effects can independently blur the image or a placeholder.</summary>
    public static readonly BindableProperty<DrawingImageView, DrawingImageColorAdjustment?> ColorAdjustmentProperty = BindableProperty<DrawingImageView, DrawingImageColorAdjustment?>.Create(nameof(ColorAdjustment), null, options: BindablePropertyOptions.AffectsRender);
    public DrawingImageColorAdjustment? ColorAdjustment { get => GetValue(ColorAdjustmentProperty); set => SetValue(ColorAdjustmentProperty, value); }
}
