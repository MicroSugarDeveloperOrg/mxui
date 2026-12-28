using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard TemplatedControl.BackgroundSizing: templates forward it to their chrome Border / ContentPresenter with
// TemplateBinding; a templated control that paints its own background applies the same inset as DrawingBorder.
public partial class DrawingTemplatedControl
{
    public static readonly BindableProperty<DrawingTemplatedControl, BackgroundSizing> BackgroundSizingProperty =
        BindableProperty<DrawingTemplatedControl, BackgroundSizing>.Create(nameof(BackgroundSizing), BackgroundSizing.OuterBorderEdge,
            validateValue: static (_, value) => value is BackgroundSizing.InnerBorderEdge or BackgroundSizing.OuterBorderEdge or BackgroundSizing.CenterBorder,
            options: BindablePropertyOptions.AffectsRender);
    /// <summary>How far the background extends under the border (default OuterBorderEdge, as before; used by the template).</summary>
    public BackgroundSizing BackgroundSizing { get => GetValue(BackgroundSizingProperty); set => SetValue(BackgroundSizingProperty, value); }
    private protected override Thickness BackgroundInset => BackgroundSizing switch
    {
        BackgroundSizing.InnerBorderEdge => BorderThickness,
        BackgroundSizing.CenterBorder => BorderThickness.Scale(0.5),
        _ => Thickness.Zero,
    };
}
