using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

#if MXUI_GTK4_CAIRO
namespace MicroSugar.Mxui.GTK4.Rendering;
#else
namespace MicroSugar.Mxui.GTK.Rendering;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

// Pango update_layout may advance its context serial even with identical Cairo
// state. Compare the actual shaping inputs before invalidating an immutable layout.
// No glyph/line pointers, bitmaps or GPU state are retained.
internal sealed class GtkCairoTextContext : IDisposable
{
    private static readonly bool Windows = RuntimeInformation.IsOSPlatform(OSPlatform.Windows);
    private static readonly bool Mac = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
    private readonly int _thread = Environment.CurrentManagedThreadId;
    private Options? _context, _candidate, _previous;
    private Matrix _matrix;
    private IntPtr _target;
    private double _scaleX, _scaleY;
    private bool _current, _disposed;

    internal bool NeedsUpdate(IntPtr cairo)
    {
        Check();
        _context ??= new Options(); _candidate ??= new Options(); _previous ??= new Options();
        var target = Target(cairo); var matrix = GetMatrix(cairo);
        DeviceScale(target, out var scaleX, out var scaleY);
        SurfaceOptions(target, _candidate); ContextOptions(cairo, _context);
        Merge(_candidate, _context);
        if (Status(_context) != 0 || Status(_candidate) != 0) throw new InvalidOperationException("Cairo text font options are unavailable.");
        if (_current && target == _target && scaleX == _scaleX && scaleY == _scaleY &&
            matrix.Xx == _matrix.Xx && matrix.Yx == _matrix.Yx && matrix.Xy == _matrix.Xy && matrix.Yy == _matrix.Yy &&
            Equal(_candidate, _previous)) return false;
        _matrix = matrix; _target = target; _scaleX = scaleX; _scaleY = scaleY; _current = true;
        // Swap bounded scratch storage; no option snapshots accumulate per frame.
        var previous = _previous; _previous = _candidate; _candidate = previous;
        return true;
    }
    internal static void CopyShapingState(IntPtr source, IntPtr destination)
    {
        var sourceTarget = Target(source);
        var destinationTarget = Target(destination);
        var matrix = GetMatrix(source);
        // Position on a parent surface does not change the logical font metrics.
        matrix.X = matrix.Y = 0;
        DeviceScale(sourceTarget, out var x, out var y);
        using var surface = new Options();
        using var context = new Options();
        SurfaceOptions(sourceTarget, surface);
        ContextOptions(source, context);
        Merge(surface, context);
        if (Windows) { SetScaleWindows(destinationTarget, x, y); SetMatrixWindows(destination, ref matrix); SetOptionsWindows(destination, surface); }
        else if (Mac) { SetScaleMac(destinationTarget, x, y); SetMatrixMac(destination, ref matrix); SetOptionsMac(destination, surface); }
        else { SetScaleLinux(destinationTarget, x, y); SetMatrixLinux(destination, ref matrix); SetOptionsLinux(destination, surface); }
    }
    internal static Cairo.Context CreateInitialMeasurement(double scale)
    {
        using var surface = new Cairo.ImageSurface(Cairo.Format.Argb32, 1, 1);
#if MXUI_GTK4_CAIRO
        SetScaleLinux(surface.Handle.DangerousGetHandle(), scale, scale);
#else
        SetScaleLinux(surface.Handle, scale, scale);
#endif
        return new Cairo.Context(surface);
    }

    internal void Invalidate() => _current = false;
    private void Check()
    {
        if (Environment.CurrentManagedThreadId != _thread) throw new InvalidOperationException("Cairo text context requires its owning UI thread.");
        if (_disposed) throw new ObjectDisposedException(nameof(GtkCairoTextContext));
    }
    public void Dispose()
    {
        if (_disposed) return;
        Check(); _disposed = true;
        _context?.Dispose(); _candidate?.Dispose(); _previous?.Dispose();
    }
    private sealed class Options : SafeHandleZeroOrMinusOneIsInvalid
    {
        internal Options() : base(true)
        {
            SetHandle(Windows ? CreateWindows() : Mac ? CreateMac() : CreateLinux());
            if (IsInvalid || Status(this) != 0) { Dispose(); throw new OutOfMemoryException("Cairo font options allocation failed."); }
        }
        protected override bool ReleaseHandle()
        { if (Windows) DestroyWindows(handle); else if (Mac) DestroyMac(handle); else DestroyLinux(handle); return true; }
    }
    [StructLayout(LayoutKind.Sequential)] private struct Matrix { internal double Xx, Yx, Xy, Yy, X, Y; }
    private static Matrix GetMatrix(IntPtr cairo)
    { Matrix matrix; if (Windows) MatrixWindows(cairo, out matrix); else if (Mac) MatrixMac(cairo, out matrix); else MatrixLinux(cairo, out matrix); return matrix; }
    private static IntPtr Target(IntPtr cairo) => Windows ? TargetWindows(cairo) : Mac ? TargetMac(cairo) : TargetLinux(cairo);
    private static int Status(Options options) => Windows ? StatusWindows(options) : Mac ? StatusMac(options) : StatusLinux(options);
    private static bool Equal(Options left, Options right) => (Windows ? EqualWindows(left, right) : Mac ? EqualMac(left, right) : EqualLinux(left, right)) != 0;
    private static void DeviceScale(IntPtr target, out double x, out double y)
    { if (Windows) ScaleWindows(target, out x, out y); else if (Mac) ScaleMac(target, out x, out y); else ScaleLinux(target, out x, out y); }
    private static void SurfaceOptions(IntPtr target, Options options)
    { if (Windows) SurfaceWindows(target, options); else if (Mac) SurfaceMac(target, options); else SurfaceLinux(target, options); }
    private static void ContextOptions(IntPtr cairo, Options options)
    { if (Windows) ContextWindows(cairo, options); else if (Mac) ContextMac(cairo, options); else ContextLinux(cairo, options); }
    private static void Merge(Options target, Options source)
    { if (Windows) MergeWindows(target, source); else if (Mac) MergeMac(target, source); else MergeLinux(target, source); }

    [DllImport("libcairo-2.dll", EntryPoint = "cairo_surface_set_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void SetScaleWindows(IntPtr surface, double x, double y);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_surface_set_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void SetScaleLinux(IntPtr surface, double x, double y);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_surface_set_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void SetScaleMac(IntPtr surface, double x, double y);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_set_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void SetMatrixWindows(IntPtr cairo, ref Matrix matrix);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_set_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void SetMatrixLinux(IntPtr cairo, ref Matrix matrix);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_set_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void SetMatrixMac(IntPtr cairo, ref Matrix matrix);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsWindows(IntPtr cairo, Options options);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsLinux(IntPtr cairo, Options options);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_set_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SetOptionsMac(IntPtr cairo, Options options);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_get_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void MatrixWindows(IntPtr cairo, out Matrix matrix);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_get_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void MatrixLinux(IntPtr cairo, out Matrix matrix);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_get_matrix", CallingConvention = CallingConvention.Cdecl)] private static extern void MatrixMac(IntPtr cairo, out Matrix matrix);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_get_target", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr TargetWindows(IntPtr cairo);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_get_target", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr TargetLinux(IntPtr cairo);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_get_target", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr TargetMac(IntPtr cairo);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_surface_get_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void ScaleWindows(IntPtr surface, out double x, out double y);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_surface_get_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void ScaleLinux(IntPtr surface, out double x, out double y);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_surface_get_device_scale", CallingConvention = CallingConvention.Cdecl)] private static extern void ScaleMac(IntPtr surface, out double x, out double y);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateWindows();
    [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateLinux();
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_create", CallingConvention = CallingConvention.Cdecl)] private static extern IntPtr CreateMac();
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyWindows(IntPtr options);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyLinux(IntPtr options);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_destroy", CallingConvention = CallingConvention.Cdecl)] private static extern void DestroyMac(IntPtr options);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_status", CallingConvention = CallingConvention.Cdecl)] private static extern int StatusWindows(Options options);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_status", CallingConvention = CallingConvention.Cdecl)] private static extern int StatusLinux(Options options);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_status", CallingConvention = CallingConvention.Cdecl)] private static extern int StatusMac(Options options);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void ContextWindows(IntPtr cairo, Options options);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void ContextLinux(IntPtr cairo, Options options);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void ContextMac(IntPtr cairo, Options options);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_surface_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SurfaceWindows(IntPtr surface, Options options);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_surface_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SurfaceLinux(IntPtr surface, Options options);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_surface_get_font_options", CallingConvention = CallingConvention.Cdecl)] private static extern void SurfaceMac(IntPtr surface, Options options);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_merge", CallingConvention = CallingConvention.Cdecl)] private static extern void MergeWindows(Options target, Options source);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_merge", CallingConvention = CallingConvention.Cdecl)] private static extern void MergeLinux(Options target, Options source);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_merge", CallingConvention = CallingConvention.Cdecl)] private static extern void MergeMac(Options target, Options source);
    [DllImport("libcairo-2.dll", EntryPoint = "cairo_font_options_equal", CallingConvention = CallingConvention.Cdecl)] private static extern int EqualWindows(Options left, Options right);
    [DllImport("libcairo.so.2", EntryPoint = "cairo_font_options_equal", CallingConvention = CallingConvention.Cdecl)] private static extern int EqualLinux(Options left, Options right);
    [DllImport("libcairo.2.dylib", EntryPoint = "cairo_font_options_equal", CallingConvention = CallingConvention.Cdecl)] private static extern int EqualMac(Options left, Options right);
}
