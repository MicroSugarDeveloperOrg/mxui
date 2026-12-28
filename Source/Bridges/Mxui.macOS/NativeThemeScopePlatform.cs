using System.Runtime.CompilerServices;
using AppKit;

namespace MicroSugar.Mxui.macOS;

internal sealed class NativeThemeScopePlatform : INativeThemeScopePlatform
{
    // Only scope roots override native inheritance. Keep the original override across switches.
    private sealed record Original(NSAppearance? Value);
    private readonly ConditionalWeakTable<NSView, Original> _originals = new();

    public bool IsSupported => true;

    public void SetThemeScope(IViewHandler handler, ThemeVariant? variant)
    {
        if (handler.PlatformView?.View is not NSView view) return;
        if (variant is null)
        {
            if (!_originals.TryGetValue(view, out var original)) return;
            _originals.Remove(view);
            view.Appearance = original.Value;
            return;
        }

        _originals.GetValue(view, static v => new Original(v.Appearance));
        var appearance = variant.Equals(ThemeVariant.Dark)
            ? NSAppearance.GetAppearance(NSAppearance.NameDarkAqua)
            : NSAppearance.GetAppearance(NSAppearance.NameAqua);
        if (view.Appearance != appearance) view.Appearance = appearance;
    }
}
