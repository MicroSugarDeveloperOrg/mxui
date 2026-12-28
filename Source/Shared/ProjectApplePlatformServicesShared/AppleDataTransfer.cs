using CoreGraphics;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui;

/// <summary>Identical MIME/UTI mapping for pasteboard and item-provider paths.</summary>
internal static class AppleDataTransfer
{
    internal static string NativeFormat(string mime) => mime switch
    {
        DataTransferPackage.Text => "public.utf8-plain-text",
        DataTransferPackage.Html => "public.html",
        DataTransferPackage.Rtf => "public.rtf",
        _ => "com.microsugar.mxui.mime." + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(DataTransferPackage.NormalizeFormat(mime))).ToLowerInvariant()
    };

    // A bitmap drawing context does not accept straight RGBA. An image provider does.
    internal static CGImage CreateImage(ClipboardImage image)
    {
        using var space = CGColorSpace.CreateSrgb();
        using var pixels = new CGDataProvider(image.Rgba32);
        return new CGImage(image.PixelWidth, image.PixelHeight, 8, 32, checked(image.PixelWidth * 4),
            space, CGImageAlphaInfo.Last, pixels, null, false, CGColorRenderingIntent.Default);
    }

    internal static ClipboardImage DecodeImage(CGImage image)
    {
        int width = checked((int)image.Width), height = checked((int)image.Height);
        var rgba = new byte[checked(width * height * 4)];
        using var space = CGColorSpace.CreateSrgb();
        using var context = new CGBitmapContext(IntPtr.Zero, width, height, 8, width * 4, space, CGImageAlphaInfo.PremultipliedLast);
        context.DrawImage(new CGRect(0, 0, width, height), image);
        Marshal.Copy(context.Data, rgba, 0, rgba.Length);
        for (int i = 0; i < rgba.Length; i += 4)
        {
            int alpha = rgba[i + 3];
            if (alpha == 0 || alpha == 255) continue;
            for (int c = i; c < i + 3; c++)
                rgba[c] = (byte)Math.Min(255, (rgba[c] * 255 + alpha / 2) / alpha);
        }
        return new ClipboardImage(width, height, rgba);
    }
}
