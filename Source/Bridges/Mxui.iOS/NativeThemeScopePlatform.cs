using System.Runtime.CompilerServices;
using UIKit;

namespace MicroSugar.Mxui.iOS;

internal sealed class NativeThemeScopePlatform : INativeThemeScopePlatform
{
    // Only scope roots override native inheritance. Keep the original override across switches.
    private sealed record Original(UIUserInterfaceStyle Value);
    private readonly ConditionalWeakTable<UIView, Original> _originals = new();

    public bool IsSupported => true;

    public void SetThemeScope(IViewHandler handler, ThemeVariant? variant)
    {
        if (handler.PlatformView?.View is not UIView view) return;
        if (variant is null)
        {
            if (!_originals.TryGetValue(view, out var original)) return;
            _originals.Remove(view);
            view.OverrideUserInterfaceStyle = original.Value;
            return;
        }

        _originals.GetValue(view, static v => new Original(v.OverrideUserInterfaceStyle));
        var appearance = variant.Equals(ThemeVariant.Dark)
            ? UIUserInterfaceStyle.Dark
            : UIUserInterfaceStyle.Light;
        if (view.OverrideUserInterfaceStyle != appearance) view.OverrideUserInterfaceStyle = appearance;
    }
}
