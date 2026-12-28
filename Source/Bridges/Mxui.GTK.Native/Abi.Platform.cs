#if NET7_0_OR_GREATER
using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native;

internal static partial class Abi
{
    static Abi()
    {
        if (!OperatingSystem.IsWindows()) return;
        NativeLibrary.SetDllImportResolver(typeof(Abi).Assembly, static (name, assembly, path) =>
        {
            // GTK3's Windows distribution uses a dash before the ABI major.
            var dll = name switch
            {
                "libgtk-3.so.0" => "libgtk-3-0.dll",
                "libatk-1.0.so.0" => "libatk-1.0-0.dll",
                "libgdk-3.so.0" => "libgdk-3-0.dll",
                "libgdk_pixbuf-2.0.so.0" => "libgdk_pixbuf-2.0-0.dll",
                "libgobject-2.0.so.0" => "libgobject-2.0-0.dll",
                "libglib-2.0.so.0" => "libglib-2.0-0.dll",
                "libgio-2.0.so.0" => "libgio-2.0-0.dll",
                "libgmodule-2.0.so.0" => "libgmodule-2.0-0.dll",
                "libpango-1.0.so.0" => "libpango-1.0-0.dll",
                "libpangocairo-1.0.so.0" => "libpangocairo-1.0-0.dll",
                "libcairo.so.2" => "libcairo-2.dll",
                _ => null
            };
            return dll == null ? IntPtr.Zero : NativeLibrary.Load(dll, assembly, path);
        });
    }
}
#endif
