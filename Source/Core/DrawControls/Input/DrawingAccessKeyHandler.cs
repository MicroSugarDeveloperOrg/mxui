using MicroSugar.Mxui.Data;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Mnemonic routed events and inheritable display hints. No native handler or registry is owned.</summary>
public static class DrawingAccessKeyHandler
{
    public static readonly BindableProperty<DrawingElement, bool> ShowAccessKeyProperty =
        BindableProperty<DrawingElement, bool>.Create("ShowAccessKey", false,
            inherits: true, options: BindablePropertyOptions.AffectsRender);
    public static bool GetShowAccessKey(DrawingElement element) => element.GetValue(ShowAccessKeyProperty);
    public static void SetShowAccessKey(DrawingElement element, bool value) => element.SetValue(ShowAccessKeyProperty, value);
    public static readonly DrawingRoutedEvent<DrawingAccessKeyPressedEventArgs> AccessKeyPressedEvent =
        DrawingRoutedEvent.Register<DrawingAccessKeyPressedEventArgs>("AccessKeyPressed", typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
    public static readonly DrawingRoutedEvent<DrawingAccessKeyEventArgs> AccessKeyEvent =
        DrawingRoutedEvent.Register<DrawingAccessKeyEventArgs>("AccessKey", typeof(IDrawingElement), DrawingRoutingStrategy.Bubble);
}
