using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;

namespace MicroSugar.Mxui.WinUI;

internal static class WinUIKeyRouting
{
    internal static bool OwnsOrigin(UIElement root, object? origin)
    {
        for (var node = origin as DependencyObject; node is not null; node = VisualTreeHelper.GetParent(node))
            if (ReferenceEquals(node, root)) return true;
        return false;
    }

    internal static void Route(KeyRoutedEventArgs native, bool isDown, IView target)
    {
        if (native.Handled || target is MxObject { IsDisposed: true }) return;
        var key = WinUIKeyMap.ToKey(native.Key);
        if (key == Input.Key.None) return;
        var args = new KeyEventArgs(key, WinUIKeyMap.CurrentModifiers(),
            isDown && native.KeyStatus.RepeatCount > 1);
        if (isDown) target.OnKeyDown(args); else target.OnKeyUp(args);
        if (args.Handled) native.Handled = true;
    }
}
