using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4;

// GirCore does not bind Cairo region constructors. These typed C ABI delegates
// create only native input geometry; neither pixels nor GPU resources are read.
internal static class Gtk4InputRegion
{
    [StructLayout(LayoutKind.Sequential)] private struct Rectangle { public int X, Y, Width, Height; }
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate nint Create();
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate int Union(nint region, ref Rectangle rectangle);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Destroy(nint region);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void Set(nint surface, nint region);
    private static readonly nint Cairo = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libcairo-2.dll" : OperatingSystem.IsMacOS() ? "libcairo.2.dylib" : "libcairo.so.2");
    private static readonly nint Gtk = NativeLibrary.Load(OperatingSystem.IsWindows() ? "libgtk-4-1.dll" : OperatingSystem.IsMacOS() ? "libgtk-4.1.dylib" : "libgtk-4.so.1");
    private static readonly Create New = Marshal.GetDelegateForFunctionPointer<Create>(NativeLibrary.GetExport(Cairo, "cairo_region_create"));
    private static readonly Union Add = Marshal.GetDelegateForFunctionPointer<Union>(NativeLibrary.GetExport(Cairo, "cairo_region_union_rectangle"));
    private static readonly Destroy Release = Marshal.GetDelegateForFunctionPointer<Destroy>(NativeLibrary.GetExport(Cairo, "cairo_region_destroy"));
    private static readonly Set ApplyNative = Marshal.GetDelegateForFunctionPointer<Set>(NativeLibrary.GetExport(Gtk, "gdk_surface_set_input_region"));
    internal static void Apply(Gdk.Surface surface, WindowInputRegion? input, bool transparent, Rect client, bool decorated)
    {
        if (!transparent && input is null) { ApplyNative(surface.Handle.DangerousGetHandle(), 0); return; }
        var region = New();
        if (region == 0) throw new InvalidOperationException("Cannot allocate GTK4 input region.");
        try
        {
            void Append(Rect r)
            {
                if (r.Width <= 0 || r.Height <= 0) return;
                var rectangle = new Rectangle { X = (int)r.X, Y = (int)r.Y, Width = (int)r.Width, Height = (int)r.Height };
                if (Add(region, ref rectangle) != 0) throw new InvalidOperationException("Cannot build GTK4 input region.");
            }
            if (!transparent && client.Width > 0 && client.Height > 0)
            {
                foreach (var r in input!.GetRectangles((int)client.Width, (int)client.Height))
                    Append(new Rect(r.X + client.X, r.Y + client.Y, r.Width, r.Height));
                if (decorated)
                {
                    Append(new Rect(0, 0, surface.GetWidth(), Math.Max(0, client.Y)));
                    Append(new Rect(0, client.Bottom, surface.GetWidth(), Math.Max(0, surface.GetHeight() - client.Bottom)));
                    Append(new Rect(0, client.Y, Math.Max(0, client.X), client.Height));
                    Append(new Rect(client.Right, client.Y, Math.Max(0, surface.GetWidth() - client.Right), client.Height));
                }
            }            ApplyNative(surface.Handle.DangerousGetHandle(), region);
        }
        finally { Release(region); }
    }
}
