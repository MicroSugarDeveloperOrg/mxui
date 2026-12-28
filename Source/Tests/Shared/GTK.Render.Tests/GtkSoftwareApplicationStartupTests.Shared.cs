using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

public partial class GtkGpuInteractionTests
{
    [DllImport("libgdk-3-0.dll", EntryPoint = "gdk_win32_window_get_handle", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint DesktopWindowHandle(nint window);
}
