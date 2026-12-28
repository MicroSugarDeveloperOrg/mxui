using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.DrawControls;

/// <summary>Standard HotKeyManager.HotKey: a key gesture that activates an element anywhere in its scene - a button clicks,
/// an element with a command executes it. The gesture is checked only while the element is visible and enabled.</summary>
public static class DrawingHotKeyManager
{
    public static readonly BindableProperty<DrawingElement, KeyGesture?> HotKeyProperty =
        BindableProperty<DrawingElement, KeyGesture?>.CreateAttached(typeof(DrawingHotKeyManager), "HotKeyManagerHotKey", null);
    public static KeyGesture? GetHotKey(DrawingElement element) => element.GetValue(HotKeyProperty);
    public static void SetHotKey(DrawingElement element, KeyGesture? value) => element.SetValue(HotKeyProperty, value);

    /// <summary>Activates <paramref name="element"/> when its hot key matches; repeats are consumed without activating again.</summary>
    internal static bool TryHandle(IDrawingElement element, KeyEventArgs args)
    {
        if (element is not DrawingElement drawing || drawing.GetValue(HotKeyProperty) is not { } gesture || !gesture.Matches(args)) return false;
        if (args.IsRepeat) return true;
        switch (element)
        {
            case DrawingButton button: button.OnClick(new ClickEventArgs(isKeyboardOriginated: true)); return true;
            case IDrawingButton { Command: { } command } source:
                var parameter = source.CommandParameter;
                if (!command.CanExecute(parameter)) return false;
                command.Execute(parameter); return true;
            default: return false;
        }
    }
}
