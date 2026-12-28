using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

// Standard TabControl.IndicatorTemplate: the selected-tab indicator built from a template instead of the theme default.
public partial class DrawingTabControl
{
    public static readonly BindableProperty<DrawingTabControl, IDrawingDataTemplate?> IndicatorTemplateProperty =
        BindableProperty<DrawingTabControl, IDrawingDataTemplate?>.Create(nameof(IndicatorTemplate), null);
    /// <summary>
    /// Template for the selection indicator of each tab header (created per header, shown on the selected one and placed
    /// on the content-facing edge by the theme's header layout). Null keeps the theme indicator.
    /// </summary>
    public IDrawingDataTemplate? IndicatorTemplate { get => GetValue(IndicatorTemplateProperty); set => SetValue(IndicatorTemplateProperty, value); }
}
