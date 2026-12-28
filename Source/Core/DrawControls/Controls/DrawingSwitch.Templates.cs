using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard ToggleSwitch.OnContentTemplate / OffContentTemplate under Mxui's CheckedContent / UncheckedContent names.
[DrawingTemplatePart("PART_CheckedContent", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
[DrawingTemplatePart("PART_UncheckedContent", typeof(DrawingContentPresenter), DrawingTemplatePartRequirement.Optional)]
public partial class DrawingSwitch
{
    public static readonly BindableProperty<DrawingSwitch, IDrawingDataTemplate?> CheckedContentTemplateProperty =
        BindableProperty<DrawingSwitch, IDrawingDataTemplate?>.Create(nameof(CheckedContentTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    public static readonly BindableProperty<DrawingSwitch, IDrawingDataTemplate?> UncheckedContentTemplateProperty =
        BindableProperty<DrawingSwitch, IDrawingDataTemplate?>.Create(nameof(UncheckedContentTemplate), null, options: BindablePropertyOptions.AffectsMeasure);
    /// <summary>Template for <see cref="CheckedContent"/> (standard OnContentTemplate).</summary>
    public IDrawingDataTemplate? CheckedContentTemplate { get => GetValue(CheckedContentTemplateProperty); set => SetValue(CheckedContentTemplateProperty, value); }
    /// <summary>Template for <see cref="UncheckedContent"/> (standard OffContentTemplate).</summary>
    public IDrawingDataTemplate? UncheckedContentTemplate { get => GetValue(UncheckedContentTemplateProperty); set => SetValue(UncheckedContentTemplateProperty, value); }
}
