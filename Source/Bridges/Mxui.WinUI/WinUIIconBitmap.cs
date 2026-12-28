using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using TerraFX.Interop.Windows;
using Windows.Graphics.Imaging;
using static TerraFX.Interop.Windows.Windows;

namespace MicroSugar.Mxui.WinUI;

// Native bitmap storage for shell icons and drag surfaces. BGRA scan lines are top-down.
internal sealed unsafe class WinUIIconBitmap : IDisposable
{
    internal HBITMAP Handle { get; }
    private readonly void* _bits;
    private readonly int _length;
    internal Span<byte> Pixels => new(_bits, _length);

    internal WinUIIconBitmap(int width, int height)
    {
        _length = checked(width * height * 4);
        var info = new BITMAPINFO { bmiHeader = new BITMAPINFOHEADER
            { biSize = (uint)sizeof(BITMAPINFOHEADER), biWidth = width, biHeight = -height, biPlanes = 1, biBitCount = 32 } };
        void* bits;
        Handle = CreateDIBSection(default, &info, 0, &bits, default, 0);
        if (Handle == default) throw new Win32Exception(Marshal.GetLastPInvokeError());
        _bits = bits;
    }

    public void Dispose() => DeleteObject(Handle);

    internal static SoftwareBitmap CreateDragPreview(SystemDragPreview preview, double scale)
    {
        if (preview.GetImage() is { } image)
        {
            var bgra = image.Rgba32;
            for (var i = 0; i < bgra.Length; i += 4)
                (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
            using var straight = SoftwareBitmap.CreateCopyFromBuffer(bgra.AsBuffer(),
                BitmapPixelFormat.Bgra8, image.PixelWidth, image.PixelHeight, BitmapAlphaMode.Straight);
            return SoftwareBitmap.Convert(straight, BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        }

        var width = (int)Math.Ceiling(260 * scale);
        var height = (int)Math.Ceiling(48 * scale);
        using var mask = new WinUIIconBitmap(width, height);
        mask.Pixels.Clear();
        DrawLabel(mask, preview.Label, width, height, scale);
        var pixels = mask.Pixels;
        var outline = Math.Max(1, (int)Math.Round(scale));
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var offset = (y * width + x) * 4;
            var coverage = pixels[offset];
            var baseColor = x < outline || y < outline || x >= width - outline || y >= height - outline
                ? preview.Border : preview.Background;
            var alpha = preview.Foreground.A * coverage / 255;
            var baseAlpha = baseColor.A * (255 - alpha) / 255;
            pixels[offset] = Blend(preview.Foreground.B, alpha, baseColor.B, baseAlpha);
            pixels[offset + 1] = Blend(preview.Foreground.G, alpha, baseColor.G, baseAlpha);
            pixels[offset + 2] = Blend(preview.Foreground.R, alpha, baseColor.R, baseAlpha);
            pixels[offset + 3] = (byte)(alpha + baseAlpha);
        }
        return SoftwareBitmap.CreateCopyFromBuffer(pixels.ToArray().AsBuffer(),
            BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
    }

    private static byte Blend(byte foreground, int alpha, byte background, int baseAlpha)
        => (byte)((foreground * alpha + background * baseAlpha + 127) / 255);

    private static void DrawLabel(WinUIIconBitmap mask, string label, int width, int height, double scale)
    {
        var dc = CreateCompatibleDC(default);
        if (dc == default) throw new Win32Exception(Marshal.GetLastPInvokeError());
        var oldBitmap = SelectObject(dc, mask.Handle);
        var metrics = new NONCLIENTMETRICSW { cbSize = (uint)sizeof(NONCLIENTMETRICSW) };
        var systemDpi = Math.Max(96, GetDpiForSystem());
        var settings = SystemParametersInfoW(SPI.SPI_GETNONCLIENTMETRICS, metrics.cbSize, &metrics, 0)
            ? metrics.lfMessageFont : new LOGFONTW { lfHeight = -12 };
        settings.lfHeight = (int)Math.Round(settings.lfHeight * (96 * scale / systemDpi));
        settings.lfQuality = 4; // ANTIALIASED_QUALITY: grayscale coverage for compositing.
        var font = CreateFontIndirectW(&settings);
        var oldFont = font == default ? default : SelectObject(dc, font);
        try
        {
            SetTextColor(dc, new COLORREF(0xFFFFFF));
            SetBkMode(dc, 1); // TRANSPARENT
            var rect = new RECT { left = (int)(10 * scale), top = 0, right = width - (int)(10 * scale), bottom = height };
            fixed (char* text = label)
                DrawTextW(dc, text, label.Length, &rect, DT.DT_SINGLELINE | DT.DT_VCENTER | DT.DT_END_ELLIPSIS | DT.DT_NOPREFIX);
            GdiFlush();
        }
        finally
        {
            if (font != default) { SelectObject(dc, oldFont); DeleteObject(font); }
            SelectObject(dc, oldBitmap);
            DeleteDC(dc);
        }
    }
}
