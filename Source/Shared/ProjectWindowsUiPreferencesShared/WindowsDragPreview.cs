using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui;

internal static class WindowsDragPreview
{
    internal static Bitmap Create(SystemDragPreview preview, double scale)
    {
        if (preview.GetImage() is { } image)
        {
            var bitmap = new Bitmap(image.PixelWidth, image.PixelHeight, PixelFormat.Format32bppArgb);
            var data = bitmap.LockBits(new(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                var bytes = image.Rgba32;
                for (var i = 0; i < bytes.Length; i += 4) (bytes[i], bytes[i + 2]) = (bytes[i + 2], bytes[i]);
                for (var y = 0; y < bitmap.Height; y++) Marshal.Copy(bytes, y * bitmap.Width * 4, data.Scan0 + y * data.Stride, bitmap.Width * 4);
            }
            finally { bitmap.UnlockBits(data); }
            return bitmap;
        }
        var result = new Bitmap((int)Math.Ceiling(260 * scale), (int)Math.Ceiling(48 * scale), PixelFormat.Format32bppArgb);
        using var graphics = Graphics.FromImage(result); graphics.ScaleTransform((float)scale, (float)scale);
        static System.Drawing.Color Color(Media.Color c) => System.Drawing.Color.FromArgb(c.A, c.R, c.G, c.B);
        graphics.Clear(Color(preview.Background)); using var pen = new Pen(Color(preview.Border)); graphics.DrawRectangle(pen, 0, 0, 259, 47);
        using var brush = new SolidBrush(Color(preview.Foreground)); using var format = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        graphics.DrawString(preview.Label, SystemFonts.MessageBoxFont!, brush, new RectangleF(10, 0, 240, 48), format);
        return result;
    }
    internal static byte[] Bgra(Bitmap bitmap)
    {
        var result = new byte[checked(bitmap.Width * bitmap.Height * 4)];
        var data = bitmap.LockBits(new(0, 0, bitmap.Width, bitmap.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { for (var y = 0; y < bitmap.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, result, y * bitmap.Width * 4, bitmap.Width * 4); }
        finally { bitmap.UnlockBits(data); }
        return result;
    }
}
