using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK4.Rendering;

internal sealed partial class Gtk4DrawingSession
{
    // Clip extents alone cannot distinguish holes or rounded corners. Only reuse when
    // Cairo can describe the entire clip as one rectangle in the current user space.
    [StructLayout(LayoutKind.Sequential)]
    private unsafe struct RectangleList
    {
        public int Status;
        public double* Rectangles;
        public int Count;
    }

    private static unsafe bool TryGetSingleClip(Cairo.Context context, out Rect clip)
    {
        clip = default;
        var handle = context.Handle.DangerousGetHandle();
        var list = OperatingSystem.IsWindows() ? CopyWindows(handle) :
            OperatingSystem.IsMacOS() ? CopyMac(handle) : CopyLinux(handle);
        if (list == null) return false;
        try
        {
            if (list->Status != 0 || list->Count != 1) return false;
            var r = list->Rectangles;
            clip = new Rect(r[0], r[1], r[2], r[3]);
            return true;
        }
        finally
        {
            if (OperatingSystem.IsWindows()) DestroyWindows(list);
            else if (OperatingSystem.IsMacOS()) DestroyMac(list);
            else DestroyLinux(list);
        }
    }

    [DllImport("libcairo-2.dll", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe RectangleList* CopyWindows(IntPtr context);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe void DestroyWindows(RectangleList* list);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe RectangleList* CopyMac(IntPtr context);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe void DestroyMac(RectangleList* list);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe RectangleList* CopyLinux(IntPtr context);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern unsafe void DestroyLinux(RectangleList* list);
}
