using System.ComponentModel;
using Microsoft.UI.Xaml;

namespace MicroSugar.Mxui.WinUI;

[EditorBrowsable(EditorBrowsableState.Never)]
public static class WinUISoftKeyboard
{
    public static nint WindowFor(XamlRoot? root) => root?.ContentIslandEnvironment is { } environment
        ? Microsoft.UI.Win32Interop.GetWindowFromWindowId(environment.AppWindowId) : 0;
}
