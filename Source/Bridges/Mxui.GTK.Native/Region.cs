using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Cairo;

[StructLayout(LayoutKind.Sequential)]
internal struct RectangleInt
{
    internal int X, Y, Width, Height;
}

internal sealed unsafe class Region : IDisposable
{
    internal IntPtr Handle { get; private set; }

    private Region(IntPtr owned) => Handle = owned;
    internal Region() : this(Abi.cairo_region_create()) { }
    internal Region(RectangleInt[] rectangles)
    {
        fixed (RectangleInt* p = rectangles)
            Handle = Abi.cairo_region_create_rectangles((IntPtr)p, rectangles.Length);
    }

    internal Region Copy() => new(Abi.cairo_region_copy(Handle));
    internal void Union(Region other) => Abi.cairo_region_union(Handle, other.Handle);
    internal int NumRectangles => Abi.cairo_region_num_rectangles(Handle);

    public void Dispose()
    {
        if (Handle != IntPtr.Zero) Abi.cairo_region_destroy(Handle);
        Handle = IntPtr.Zero;
    }
}
