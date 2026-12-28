using System.Runtime.CompilerServices;
using Microsoft.UI.Xaml;

namespace MicroSugar.Mxui.WinUI;

/// <summary>An area with its own light or dark variant: XAML hands <c>RequestedTheme</c> down to the controls inside.</summary>
internal sealed class NativeThemeScopePlatform : INativeThemeScopePlatform
{
    // What the elements had before an area started there. Others keep a theme that the application gave them.
    private readonly ConditionalWeakTable<FrameworkElement, object> _originals = new();

    public bool IsSupported => true;

    public void SetThemeScope(IViewHandler handler, ThemeVariant? variant)
    {
        if (handler.PlatformView?.View is not FrameworkElement element) return;
        if (variant is null)
        {
            if (!_originals.TryGetValue(element, out var original)) return;
            _originals.Remove(element);
            element.RequestedTheme = (ElementTheme)original;
            return;
        }
        if (!_originals.TryGetValue(element, out _)) _originals.Add(element, element.RequestedTheme);
        var theme = variant.Equals(ThemeVariant.Dark) ? ElementTheme.Dark : ElementTheme.Light;
        if (element.RequestedTheme != theme) element.RequestedTheme = theme;
    }
}
