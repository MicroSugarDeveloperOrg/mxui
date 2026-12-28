using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.RenderSample.Views.Windows;

/// <summary>Sample style selector only. Window behavior remains entirely in the framework.</summary>
public sealed class TitleBarCaptionButtons : DrawingWindowCaptionButtons
{
    public static readonly BindableProperty<TitleBarCaptionButtons, bool> AlternateProperty =
        BindableProperty<TitleBarCaptionButtons, bool>.Create(nameof(Alternate), false, options: BindablePropertyOptions.AffectsRender);
    public bool Alternate { get => GetValue(AlternateProperty); set => SetValue(AlternateProperty, value); }
}
