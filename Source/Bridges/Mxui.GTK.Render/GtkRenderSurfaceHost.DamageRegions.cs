using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

public sealed partial class GtkRenderSurfaceHost
{
    private static readonly bool WindowsCairo = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    private static readonly bool MacCairo = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CairoRectangleList
    {
        internal readonly int Status;
        internal readonly nint Rectangles;
        internal readonly int Count;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly struct CairoRectangle
    {
        internal readonly double X, Y, Width, Height;
    }

    private static Rect[]? ReadClipRectangles(Cairo.Context context)
    {
        var handle = WindowsCairo ? CopyWindows(context.Handle) :
            MacCairo ? CopyMac(context.Handle) : CopyLinux(context.Handle);
        if (handle == 0) return null;
        try
        {
            var list = Marshal.PtrToStructure<CairoRectangleList>(handle);
            const int maximumNativeRectangles = 128;
            if (list.Status != 0 || list.Count <= 0 || list.Count > maximumNativeRectangles) return null;
            var rectangles = new Rect[list.Count];
            var size = Marshal.SizeOf<CairoRectangle>();
            for (var i = 0; i < rectangles.Length; i++)
            {
                var native = Marshal.PtrToStructure<CairoRectangle>(list.Rectangles + i * size);
                rectangles[i] = new Rect(native.X, native.Y, native.Width, native.Height);
            }
            return rectangles;
        }
        finally
        {
            if (WindowsCairo) DestroyWindows(handle);
            else if (MacCairo) DestroyMac(handle);
            else DestroyLinux(handle);
        }
    }

    [DllImport("libcairo-2.dll", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CopyWindows(nint context);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CopyMac(nint context);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_copy_clip_rectangle_list", CallingConvention = CallingConvention.Cdecl)]
    private static extern nint CopyLinux(nint context);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DestroyWindows(nint list);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DestroyMac(nint list);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_rectangle_list_destroy", CallingConvention = CallingConvention.Cdecl)]
    private static extern void DestroyLinux(nint list);
}
