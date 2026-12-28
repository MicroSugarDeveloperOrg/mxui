using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public abstract partial class DrawingElement
{
    /// <summary>Inherited popup hosting policy. Explicit PresentationMode on a popup takes precedence.</summary>
    public static readonly BindableProperty<DrawingElement, DrawingPopupPresentationMode> PopupPresentationModeProperty =
        BindableProperty<DrawingElement, DrawingPopupPresentationMode>.Create(nameof(PopupPresentationMode), DrawingPopupPresentationMode.Scene,
            inherits: true, validateValue: static (_, value) => value is DrawingPopupPresentationMode.Scene or DrawingPopupPresentationMode.Native,
            propertyChanged: static (element, _, _) => element.OnPopupPresentationModeChanged());
    public DrawingPopupPresentationMode PopupPresentationMode
    { get => GetValue(PopupPresentationModeProperty); set => SetValue(PopupPresentationModeProperty, value); }
    protected virtual void OnPopupPresentationModeChanged() { }
}
