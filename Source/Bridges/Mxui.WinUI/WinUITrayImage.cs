using System.Runtime.InteropServices;
using TerraFX.Interop.Windows;
using Windows.Graphics.Imaging;
using static TerraFX.Interop.Windows.Windows;

namespace MicroSugar.Mxui.WinUI;

internal static class WinUITrayImage
{
    internal readonly record struct Pixels(byte[] Bgra, int Width, int Height);

    internal static async Task<Pixels?> DecodeAsync(ImageSource source)
    {
        try
        {
            using var input = await OpenAsync(source).ConfigureAwait(false);
            if (input is null) return null;
            using var stream = input.AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            if (decoder.PixelWidth == 0 || decoder.PixelHeight == 0) return null;
            var scale = Math.Min((double)GetSystemMetrics(SM.SM_CXSMICON) / decoder.PixelWidth,
                                 (double)GetSystemMetrics(SM.SM_CYSMICON) / decoder.PixelHeight);
            var width = Math.Max(1, (int)Math.Round(decoder.PixelWidth * scale));
            var height = Math.Max(1, (int)Math.Round(decoder.PixelHeight * scale));
            var transform = new BitmapTransform
                { ScaledWidth = (uint)width, ScaledHeight = (uint)height, InterpolationMode = BitmapInterpolationMode.Fant };
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                transform, ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            var bgra = pixels.DetachPixelData();
            return bgra.Length == checked(width * height * 4) ? new(bgra, width, height) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
                                      COMException or NotSupportedException or ObjectDisposedException)
        {
            return null;
        }
    }

    private static async Task<Stream?> OpenAsync(ImageSource source)
    {
        if (source.ToLocalFilePath() is { } path) return File.OpenRead(path);
        if (source.Bytes is { } bytes) return new MemoryStream(bytes, writable: false);
        if (source.Stream is not { } input) return null;
        var copy = new MemoryStream();
        try
        {
            await input.CopyToAsync(copy).ConfigureAwait(false);
            copy.Position = 0;
            return copy;
        }
        catch { copy.Dispose(); throw; }
    }

    internal static unsafe HICON CreateIcon(Pixels image)
    {
        using var color = new WinUIIconBitmap(image.Width, image.Height);
        image.Bgra.CopyTo(color.Pixels);
        // A color icon still needs a monochrome mask. Its scan lines are word-aligned.
        var clearMask = new byte[((image.Width + 15) / 16) * 2 * image.Height];
        fixed (byte* maskPixels = clearMask)
        {
            var mask = CreateBitmap(image.Width, image.Height, 1, 1, maskPixels);
            if (mask == default) return default;
            try
            {
                var info = new ICONINFO { fIcon = true, hbmColor = color.Handle, hbmMask = mask };
                return CreateIconIndirect(&info);
            }
            finally { DeleteObject(mask); }
        }
    }
}
