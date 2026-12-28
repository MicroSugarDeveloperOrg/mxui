using System;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

internal enum HintMetrics { Default, Off, On }
internal readonly struct PointD(double x, double y)
{
    internal readonly double X = x, Y = y;
}
internal sealed class FontOptions() : Resource(Abi.cairo_font_options_create())
{
    internal HintMetrics HintMetrics { set => Abi.cairo_font_options_set_hint_metrics(Handle, (int)value); }
    protected override void Release(IntPtr value) => Abi.cairo_font_options_destroy(value);
}
internal enum Format { Argb32 = 0 }
internal enum Status { Success = 0 }
internal enum Extend { Pad = 3 }
internal enum Filter { Best = 2, Nearest = 3, Bilinear = 4 }
internal enum LineJoin { Miter, Round, Bevel }
internal enum LineCap { Butt, Round, Square }
internal enum Antialias { Default, None }
internal enum FillRule { Winding, EvenOdd }
internal enum Operator { Clear, Source, Over, In, Out, Atop, Dest, DestOver, DestIn, DestOut, DestAtop, Xor, Add }

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Matrix(double xx, double yx, double xy, double yy, double x0, double y0)
{
    internal readonly double Xx = xx, Yx = yx, Xy = xy, Yy = yy, X0 = x0, Y0 = y0;
}

internal readonly struct Color(double r, double g, double b, double a)
{
    internal readonly double R = r, G = g, B = b, A = a;
}

// Cairo frequently retains a second reference (target, source or recording).
// Release exactly the reference returned by each constructor or copy operation.
internal abstract class Resource(IntPtr handle) : IDisposable
{
    private IntPtr owned = handle != IntPtr.Zero ? handle : throw new OutOfMemoryException();
    internal IntPtr Handle => owned != IntPtr.Zero ? owned : throw new ObjectDisposedException(GetType().Name);
    protected abstract void Release(IntPtr value);
    public void Dispose()
    {
        var value = owned;
        owned = IntPtr.Zero;
        if (value != IntPtr.Zero) Release(value);
    }
}

internal sealed class ImageSurface(Format format, int width, int height)
    : Resource(Abi.cairo_image_surface_create((int)format, width, height))
{
    internal int Width { get; } = width;
    internal int Height => height;
    internal Status Status => (Status)Abi.cairo_surface_status(Handle);
    internal PointD DeviceScale { set => Abi.cairo_surface_set_device_scale(Handle, value.X, value.Y); }
    internal int Stride => Abi.cairo_image_surface_get_stride(Handle);
    internal IntPtr DataPtr => Abi.cairo_image_surface_get_data(Handle);
    internal byte[] Data
    {
        get
        {
            Flush();
            var bytes = new byte[checked(Stride * height)];
            Marshal.Copy(DataPtr, bytes, 0, bytes.Length);
            return bytes;
        }
    }
    internal void Flush() => Abi.cairo_surface_flush(Handle);
    internal void MarkDirty() => Abi.cairo_surface_mark_dirty(Handle);
    protected override void Release(IntPtr value) => Abi.cairo_surface_destroy(value);
}

internal sealed class Path(IntPtr path) : Resource(path)
{
    protected override void Release(IntPtr value) => Abi.cairo_path_destroy(value);
}

internal unsafe class Pattern(IntPtr pattern) : Resource(pattern)
{
    internal Extend Extend { set => Abi.cairo_pattern_set_extend(Handle, (int)value); }
    internal Matrix Matrix { set => Abi.cairo_pattern_set_matrix(Handle, (IntPtr)(&value)); }
    protected override void Release(IntPtr value) => Abi.cairo_pattern_destroy(value);
}

internal sealed class SurfacePattern(ImageSurface surface) : Pattern(Abi.cairo_pattern_create_for_surface(surface.Handle))
{
    internal Filter Filter { set => Abi.cairo_pattern_set_filter(Handle, (int)value); }
}

internal abstract class Gradient(IntPtr pattern) : Pattern(pattern)
{
    internal void AddColorStop(double offset, Color c) =>
        Abi.cairo_pattern_add_color_stop_rgba(Handle, offset, c.R, c.G, c.B, c.A);
}

internal sealed class LinearGradient(double x0, double y0, double x1, double y1)
    : Gradient(Abi.cairo_pattern_create_linear(x0, y0, x1, y1)) { }

internal sealed class RadialGradient(double x0, double y0, double r0, double x1, double y1, double r1)
    : Gradient(Abi.cairo_pattern_create_radial(x0, y0, r0, x1, y1, r1)) { }

// A draw callback borrows its cairo_t only until it returns.
internal sealed unsafe class Context : Resource
{
    private readonly bool owns;
    internal Context(ImageSurface target) : base(Abi.cairo_create(target.Handle)) => owns = true;
    private Context(IntPtr borrowed) : base(borrowed) { }
    internal static Context Borrow(IntPtr context) => new(context);
    protected override void Release(IntPtr value) { if (owns) Abi.cairo_destroy(value); }

    internal Status Status => (Status)Abi.cairo_status(Handle);
    internal Matrix Matrix
    {
        get { Matrix matrix; Abi.cairo_get_matrix(Handle, (IntPtr)(&matrix)); return matrix; }
        set => Abi.cairo_set_matrix(Handle, (IntPtr)(&value));
    }
    internal FontOptions FontOptions
    {
        get
        {
            var options = new FontOptions();
            Abi.cairo_get_font_options(Handle, options.Handle);
            return options;
        }
        set => Abi.cairo_set_font_options(Handle, value.Handle);
    }
    internal Operator Operator
    {
        get => (Operator)Abi.cairo_get_operator(Handle);
        set => Abi.cairo_set_operator(Handle, (int)value);
    }
    internal double LineWidth
    {
        get => Abi.cairo_get_line_width(Handle);
        set => Abi.cairo_set_line_width(Handle, value);
    }
    internal Antialias Antialias { set => Abi.cairo_set_antialias(Handle, (int)value); }
    internal FillRule FillRule { set => Abi.cairo_set_fill_rule(Handle, (int)value); }
    internal LineJoin LineJoin { set => Abi.cairo_set_line_join(Handle, (int)value); }
    internal LineCap LineCap { set => Abi.cairo_set_line_cap(Handle, (int)value); }
    internal double MiterLimit { set => Abi.cairo_set_miter_limit(Handle, value); }
    internal void SetDash(double[] dashes, double offset)
    {
        fixed (double* p = dashes) Abi.cairo_set_dash(Handle, (IntPtr)p, dashes.Length, offset);
    }
    internal void SetSource(Pattern pattern) => Abi.cairo_set_source(Handle, pattern.Handle);
    internal void SetSourceSurface(ImageSurface surface, double x, double y) => Abi.cairo_set_source_surface(Handle, surface.Handle, x, y);
    internal void SetSourceRGB(double r, double g, double b) => SetSourceRGBA(r, g, b, 1);
    internal void SetSourceRGBA(double r, double g, double b, double a) => Abi.cairo_set_source_rgba(Handle, r, g, b, a);
    internal void Transform(Matrix matrix) => Abi.cairo_transform(Handle, (IntPtr)(&matrix));
    internal void Scale(double x, double y) => Abi.cairo_scale(Handle, x, y);
    internal void Translate(double x, double y) => Abi.cairo_translate(Handle, x, y);
    internal void IdentityMatrix() => Abi.cairo_identity_matrix(Handle);
    internal void Save() => Abi.cairo_save(Handle);
    internal void Restore() => Abi.cairo_restore(Handle);
    internal void NewPath() => Abi.cairo_new_path(Handle);
    internal void ClosePath() => Abi.cairo_close_path(Handle);
    internal Path CopyPath() => new(Abi.cairo_copy_path(Handle));
    internal void AppendPath(Path path) => Abi.cairo_append_path(Handle, path.Handle);
    internal void MoveTo(double x, double y) => Abi.cairo_move_to(Handle, x, y);
    internal void LineTo(double x, double y) => Abi.cairo_line_to(Handle, x, y);
    internal void CurveTo(double x, double y, double u, double v, double a, double b) => Abi.cairo_curve_to(Handle, x, y, u, v, a, b);
    internal void Arc(double x, double y, double r, double start, double end) => Abi.cairo_arc(Handle, x, y, r, start, end);
    internal void Rectangle(double x, double y, double w, double h) => Abi.cairo_rectangle(Handle, x, y, w, h);
    internal void Clip() => Abi.cairo_clip(Handle);
    internal void Stroke() => Abi.cairo_stroke(Handle);
    internal void Fill() => Abi.cairo_fill(Handle);
    internal void Paint() => Abi.cairo_paint(Handle);
    internal void PaintWithAlpha(double alpha) => Abi.cairo_paint_with_alpha(Handle, alpha);
    internal void PushGroup() => Abi.cairo_push_group(Handle);
    internal Pattern PopGroup() => new(Abi.cairo_pop_group(Handle));
    internal void PopGroupToSource() => Abi.cairo_pop_group_to_source(Handle);
    internal void Mask(Pattern pattern) => Abi.cairo_mask(Handle, pattern.Handle);
    internal (double X, double Y, double Width, double Height) ClipExtents() => Extents(true);
    internal (double X, double Y, double Width, double Height) PathExtents() => Extents(false);
    private (double, double, double, double) Extents(bool clip)
    {
        double x, y, x2, y2;
        if (clip) Abi.cairo_clip_extents(Handle, (IntPtr)(&x), (IntPtr)(&y), (IntPtr)(&x2), (IntPtr)(&y2));
        else Abi.cairo_path_extents(Handle, (IntPtr)(&x), (IntPtr)(&y), (IntPtr)(&x2), (IntPtr)(&y2));
        return (x, y, x2 - x, y2 - y);
    }
}
