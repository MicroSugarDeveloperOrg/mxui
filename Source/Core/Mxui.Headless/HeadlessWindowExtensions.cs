using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.Headless;

public static class HeadlessWindowExtensions
{
    private static HeadlessSceneHost Host(IWindow window)
    {
        if (window.Handler is HeadlessPlatform.Handler { Blocked: true })
            throw new InvalidOperationException("The owner window is blocked by a modal dialog.");
        return (window.Handler as HeadlessPlatform.Handler)?.Host
            ?? throw new InvalidOperationException("Show a headless window containing a drawing scene first.");
    }

    public static DrawingImage CaptureFrame(this IWindow window)
        => HeadlessNative.Capture(window, window.Handler as HeadlessPlatform.Handler ??
            throw new InvalidOperationException("Use a headless window."),
            MxuiApplication.SharedApplication.Capabilities.Get<IMeasureCapability<TextLayoutRequest>>()
            as IDrawingSnapshotFeature ?? throw new InvalidOperationException("Register a snapshot backend with UseSkiaSnapshots()."));

    public static void MouseMove(this IWindow window, Point position, ModifierKeys modifiers = default)
        => Host(window).MouseMove(position, modifiers);

    public static void MouseDown(this IWindow window, Point position, MouseButton button = MouseButton.Left, ModifierKeys modifiers = default)
        => Host(window).MouseDown(position, button, modifiers);

    public static void MouseUp(this IWindow window, Point position, MouseButton button = MouseButton.Left, ModifierKeys modifiers = default)
        => Host(window).MouseUp(position, button, modifiers);

    public static void MouseWheel(this IWindow window, Point position, double deltaY, double deltaX = 0, ModifierKeys modifiers = default)
        => Host(window).MouseWheel(position, deltaY, deltaX, modifiers);

    public static void TouchDown(this IWindow window, Point position, int id = 0)
        => Host(window).TouchDown(position, id);

    public static void TouchMove(this IWindow window, Point position, int id = 0)
        => Host(window).TouchMove(position, id);

    public static void TouchUp(this IWindow window, Point position, int id = 0)
        => Host(window).TouchUp(position, id);

    public static void KeyDown(this IWindow window, Key key, ModifierKeys modifiers = default)
        => Host(window).KeyDown(key, modifiers);

    public static void KeyUp(this IWindow window, Key key, ModifierKeys modifiers = default)
        => Host(window).KeyUp(key, modifiers);

    public static void KeyPress(this IWindow window, Key key, ModifierKeys modifiers = default)
        => Host(window).KeyPress(key, modifiers);

    public static void KeyTextInput(this IWindow window, string text)
        => Host(window).KeyTextInput(text);

    public static void Click(this IWindow window, IDrawingElement element)
        => Host(window).Click(element);

    public static IDrawingSemanticElement Find(this IWindow window, string name, DrawingSemanticRole? role = null)
        => Host(window).Find(name, role);
}
