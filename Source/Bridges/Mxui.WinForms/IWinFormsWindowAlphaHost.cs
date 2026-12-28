using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.WinForms;

/// <summary>Bridge between an ordinary transparent Window and retained drawing
/// surfaces. GPU composition and software bitmap publication are separate routes.
/// No route permits GPU readback or promises native child-control composition.</summary>
public interface IWinFormsWindowAlphaHost
{
    bool UsesPerPixelAlpha { get; }
    bool UsesGpuComposition { get; }
    double AlphaOpacity { get; }
    event EventHandler? AlphaChanged;
    /// <summary>Selected by the mounted GPU host before presentation, never by a sample.</summary>
    void SetGpuPresenter(bool enabled);
    void RegisterSurface(Control surface, bool gpu);
    void UnregisterSurface(Control surface);
    WindowSurfacePlacement GetSurfacePlacement(Control surface);
    void RefreshSurface(Control surface);
    /// <summary>Validate a borderless drawing surface and borrow the framework-owned
    /// GPU presentation HWND. It is distinct from the focus/input HWND; never destroy it.</summary>
    nint GetCompositionWindow(System.Windows.Forms.Control surface);
    void PresentAlpha(Bitmap bitmap, System.Windows.Forms.Control surface);
}

internal static class LayeredWindowPresentation
{
    internal static void Present(nint window, Bitmap bitmap, byte opacity)
    {
        nint dc = CreateCompatibleDC(0), image = 0, previous = 0;
        if (dc == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        try
        {
            // GetHbitmap's background conversion can discard alpha. Copy the existing
            // premultiplied bytes into a top-down DIB instead.
            var header = new BitmapInfo { Size = 40, Width = bitmap.Width, Height = -bitmap.Height,
                Planes = 1, BitCount = 32 };
            image = CreateDIBSection(dc, ref header, 0, out var pixels, 0, 0);
            if (image == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            previous = SelectObject(dc, image);
            var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height),
                ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var row = new byte[checked(bitmap.Width * 4)];
                for (var y = 0; y < bitmap.Height; y++)
                {
                    Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                    Marshal.Copy(row, 0, pixels + y * row.Length, row.Length);
                }
            }
            finally { bitmap.UnlockBits(data); }
            var size = new NativeSize(bitmap.Width, bitmap.Height);
            var source = new NativePoint();
            var blend = new Blend { ConstantAlpha = opacity, AlphaFormat = 1 };
            if (!UpdateLayeredWindow(window, 0, 0, ref size, dc, ref source, 0, ref blend, 2))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally
        {
            if (previous != 0) SelectObject(dc, previous);
            if (image != 0) DeleteObject(image);
            DeleteDC(dc);
        }
    }
    [StructLayout(LayoutKind.Sequential)] private struct BitmapInfo
    { public uint Size; public int Width, Height; public ushort Planes, BitCount; public uint Compression, ImageSize; public int XPels, YPels; public uint Used, Important; }
    [StructLayout(LayoutKind.Sequential)] private struct NativeSize(int width, int height) { public int Width = width, Height = height; }
    [StructLayout(LayoutKind.Sequential)] private struct NativePoint { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] private struct Blend { public byte Operation, Flags, ConstantAlpha, AlphaFormat; }
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateLayeredWindow(nint window, nint screen, nint position, ref NativeSize size, nint source, ref NativePoint origin, uint key, ref Blend blend, uint flags);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateDIBSection(nint dc, ref BitmapInfo info, uint usage, out nint pixels, nint section, uint offset);
    [DllImport("gdi32.dll", SetLastError = true)] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint value);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteObject(nint value);
    [DllImport("gdi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DeleteDC(nint dc);
}
