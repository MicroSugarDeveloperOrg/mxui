using System.Runtime.InteropServices;
using MicroSugar.Mxui.HarmonyOS.Native;

namespace MicroSugar.Mxui.HarmonyOS.Rendering;

// A window buffer owns the native buffer. Only the mapping and the request belong to us.
internal sealed unsafe partial class OhosWindowBuffer : IOhosWindowBuffer
{
    private const int Rgba8888 = 12; // NATIVEBUFFER_PIXEL_FMT_RGBA_8888
    private nint _window, _buffer, _mapped, _bitmap, _canvas;
    private int _height;

    [StructLayout(LayoutKind.Sequential)]
    private struct Config { public int Width, Height, Format, Usage, Stride; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd { public int Fd; public short Events, Returned; }

    [LibraryImport("libc.so", EntryPoint = "poll")]
    private static partial int Poll(PollFd* fd, nuint count, int milliseconds);
    [LibraryImport("libc.so", EntryPoint = "close")]
    private static partial int Close(int fd);

    // Fixed argument layouts of NativeWindowHandleOpt for the two supported 64-bit ABIs.
    [LibraryImport("libnative_window.so", EntryPoint = "OH_NativeWindow_NativeWindowHandleOpt")]
    private static partial int Geometry(nint window, int operation, int width, int height);
    [LibraryImport("libnative_window.so", EntryPoint = "OH_NativeWindow_NativeWindowHandleOpt")]
    private static partial int Format(nint window, int operation, int format);
    [LibraryImport("libnative_window.so", EntryPoint = "OH_NativeWindow_NativeWindowHandleOpt")]
    private static partial int Usage(nint window, int operation, ulong flags);

    public void Configure(nint window, int width, int height)
    {
        Check(Geometry(window, 0, width, height), "SET_BUFFER_GEOMETRY");
        Check(Format(window, 3, Rgba8888), "SET_FORMAT");
        Check(Usage(window, 5, 1 | 2 | (1 << 9)), "SET_USAGE"); // CPU read/write, HW texture
    }

    /// <summary>For a window that EGL draws into with per-pixel alpha.</summary>
    internal static void ConfigureTranslucent(nint window, int width, int height)
    {
        Check(Geometry(window, 0, width, height), "SET_BUFFER_GEOMETRY");
        Check(Format(window, 3, Rgba8888), "SET_FORMAT");
    }

    public uint Sequence { get; private set; }

    public nint Acquire(nint window, int width, int height)
    {
        int fence = -1;
        nint buffer = 0;
        try
        {
            Check(Abi.OH_NativeWindow_NativeWindowRequestBuffer(window, (nint)(&buffer), (nint)(&fence)), "RequestBuffer");
            _window = window;
            _buffer = buffer;
            _height = height;
            if (fence >= 0)
            {
                var fd = new PollFd { Fd = fence, Events = 1 };
                if (Poll(&fd, 1, 16) != 1 || (fd.Returned & 1) == 0)
                    throw new InvalidOperationException("Window buffer acquire fence not signalled.");
            }
        }
        finally { if (fence >= 0) Close(fence); }

        nint native = 0;
        Check(Abi.OH_NativeBuffer_FromNativeWindowBuffer(buffer, (nint)(&native)), "FromNativeWindowBuffer");
        Config config = default;
        Abi.OH_NativeBuffer_GetConfig(native, (nint)(&config));
        Validate(width, height, config.Width, config.Height, config.Format, config.Stride);
        nint pixels = 0;
        Check(Abi.OH_NativeBuffer_Map(native, (nint)(&pixels)), "Map");
        _mapped = native;
        _bitmap = BindPixels(width, height, pixels, config.Stride, OhosAlphaFormat.Premul);
        _canvas = Abi.OH_Drawing_CanvasCreate();
        if (_canvas == 0) throw new InvalidOperationException("Canvas creation failed.");
        Abi.OH_Drawing_CanvasBind(_canvas, _bitmap);
        Sequence = Abi.OH_NativeBuffer_GetSeqNum(native);
        return _canvas;
    }

    internal static void Validate(int width, int height, int actualWidth, int actualHeight, int format, int stride)
    {
        if (width <= 0 || height <= 0 || width != actualWidth || height != actualHeight ||
            format != Rgba8888 || stride < width * 4L)
            throw new InvalidOperationException($"Unexpected window buffer {actualWidth}x{actualHeight}, format {format}, stride {stride}.");
    }

    internal static nint BindPixels(int width, int height, nint pixels, int stride, OhosAlphaFormat alpha)
    {
        int* info = stackalloc int[] { width, height, (int)OhosColorFormat.Rgba8888, (int)alpha };
        nint bitmap = Abi.OH_Drawing_BitmapCreateFromPixels((nint)info, pixels, (uint)stride);
        return bitmap != 0 ? bitmap : throw new InvalidOperationException("BitmapCreateFromPixels failed.");
    }

    /// <summary>The system counts the damage of a buffer from its bottom edge, as EGL does, although the header does not
    /// say so. A region counted from the top refreshes the mirrored part of the screen and leaves the changed one stale.</summary>
    internal static (int X, int Y, uint Width, uint Height) Damage(Rect pixels, int height)
        => checked(((int)pixels.X, height - (int)pixels.Y - (int)pixels.Height, (uint)pixels.Width, (uint)pixels.Height));

    public void Release(bool submit, Rect? pixelRepair = null)
    {
        var buffer = _buffer;
        _buffer = 0;
        try
        {
            if (_canvas != 0) Abi.OH_Drawing_CanvasDestroy(_canvas);
            if (_bitmap != 0) Abi.OH_Drawing_BitmapDestroy(_bitmap);
            if (_mapped != 0) Check(Abi.OH_NativeBuffer_Unmap(_mapped), "Unmap");
            if (submit && buffer != 0)
            {
                OhosNativeWindowRegion region = default;
                OhosNativeWindowRect rect = default;
                if (pixelRepair is { } pixels)
                {
                    (rect.X, rect.Y, rect.W, rect.H) = Damage(pixels, _height);
                    region.Rects = &rect;
                    region.RectNumber = 1;
                }
                Check(OhosNativeWindowApi.FlushBuffer(_window, buffer, -1, region), "FlushBuffer");
                buffer = 0;
            }
        }
        finally
        {
            _canvas = _bitmap = _mapped = 0;
            if (buffer != 0) Abi.OH_NativeWindow_NativeWindowAbortBuffer(_window, buffer);
            _window = 0;
        }
    }

    private static void Check(int result, string operation)
    {
        if (result != 0) throw new InvalidOperationException($"OHNativeWindow {operation} failed ({result}).");
    }
}
