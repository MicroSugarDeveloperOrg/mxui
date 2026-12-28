using System.Runtime.InteropServices.JavaScript;

namespace MicroSugar.Mxui.Wasm;

/// <summary>Declare the CSS scheme only where an area starts. Native controls inherit it.</summary>
internal sealed partial class NativeThemeScopePlatform : INativeThemeScopePlatform
{
    [JSImport("setNativeThemeScope", "mxui")]
    private static partial void Apply(JSObject element, string scheme);

    public bool IsSupported => true;

    public void SetThemeScope(IViewHandler handler, ThemeVariant? variant)
    {
        if (handler.PlatformView?.View is JSObject element)
            Apply(element, variant is null ? "" : variant.Equals(ThemeVariant.Dark) ? "dark" : "light");
    }
}
