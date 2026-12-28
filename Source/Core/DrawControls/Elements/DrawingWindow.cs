using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

public enum DrawingWindowInputRole { Auto, Include, Exclude }

/// <summary>Styleable window semantics on arbitrary drawing elements. No appearance or platform objects.</summary>
public static partial class DrawingWindow
{
    public static readonly BindableProperty<DrawingElement, int?> ImageAlphaThresholdProperty =
        BindableProperty<DrawingElement, int?>.CreateAttached("ImageAlphaThreshold", null,
            validateValue: (_, value) => value is null || value is >= 0 and <= 255, options: BindablePropertyOptions.AffectsRender);
    public static void SetImageAlphaThreshold(DrawingElement element, int? value) => element.SetValue(ImageAlphaThresholdProperty, value);
    public static int? GetImageAlphaThreshold(DrawingElement element) => element.GetValue(ImageAlphaThresholdProperty);
    public static readonly BindableProperty<DrawingElement, WindowChromeRole> ChromeRoleProperty =
        BindableProperty<DrawingElement, WindowChromeRole>.CreateAttached("ChromeRole", WindowChromeRole.Auto,
            validateValue: (_, v) => v >= WindowChromeRole.Auto && v <= WindowChromeRole.BottomRight,
            options: BindablePropertyOptions.AffectsRender);
    public static void SetChromeRole(DrawingElement element, WindowChromeRole value) => element.SetValue(ChromeRoleProperty, value);
    public static WindowChromeRole GetChromeRole(DrawingElement element) => element.GetValue(ChromeRoleProperty);
    internal static WindowChromeRole GetChromeRole(IDrawingElement element) => element is DrawingElement e ? GetChromeRole(e) : WindowChromeRole.Auto;
    public static readonly BindableProperty<DrawingElement, DrawingWindowInputRole> InputRoleProperty =
        BindableProperty<DrawingElement, DrawingWindowInputRole>.CreateAttached("InputRole", DrawingWindowInputRole.Auto,
            validateValue: (_, v) => v >= DrawingWindowInputRole.Auto && v <= DrawingWindowInputRole.Exclude,
            options: BindablePropertyOptions.AffectsRender);
    public static void SetInputRole(DrawingElement element, DrawingWindowInputRole value) => element.SetValue(InputRoleProperty, value);
    public static DrawingWindowInputRole GetInputRole(DrawingElement element) => element.GetValue(InputRoleProperty);
    internal static DrawingWindowInputRole GetInputRole(IDrawingElement element) => element is DrawingElement e ? GetInputRole(e) : DrawingWindowInputRole.Auto;
    public static readonly BindableProperty<DrawingElement, WindowInputRegion?> InputGeometryProperty =
        BindableProperty<DrawingElement, WindowInputRegion?>.CreateAttached("InputGeometry", null, options: BindablePropertyOptions.AffectsRender);
    public static void SetInputGeometry(DrawingElement element, WindowInputRegion? value) => element.SetValue(InputGeometryProperty, value);
    public static WindowInputRegion? GetInputGeometry(DrawingElement element) => element.GetValue(InputGeometryProperty);
    internal static WindowInputRegion? GetInputGeometry(IDrawingElement element) => element is DrawingElement e ? GetInputGeometry(e) : null;
    public static readonly BindableProperty<DrawingElement, WindowCaptionButtons> CaptionButtonProperty =
        BindableProperty<DrawingElement, WindowCaptionButtons>.CreateAttached("CaptionButton", WindowCaptionButtons.None,
            validateValue: (_, value) => value is WindowCaptionButtons.None or WindowCaptionButtons.Minimize or WindowCaptionButtons.Maximize or WindowCaptionButtons.Close);
    public static void SetCaptionButton(DrawingElement element, WindowCaptionButtons value) => element.SetValue(CaptionButtonProperty, value);
    public static WindowCaptionButtons GetCaptionButton(DrawingElement element) => element.GetValue(CaptionButtonProperty);
}
