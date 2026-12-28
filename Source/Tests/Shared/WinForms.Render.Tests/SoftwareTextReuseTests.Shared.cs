using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms.Rendering;
using Ink = MicroSugar.Mxui.Media.Colors;
using Point = MicroSugar.Mxui.Point;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.WinForms.Render.Tests;


public partial class SoftwareTextReuseTests
{
    public TestContext TestContext { get; set; } = null!;

    private static byte[] Pixels(IDrawingSession session, Bitmap bitmap, Graphics graphics)
    {
        if (SecondEngine.Pixels(session) is { } own) return own;
        graphics.Flush();
        var data = bitmap.LockBits(new Rectangle(0, 0, bitmap.Width, bitmap.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly,
            System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var pixels = new byte[data.Stride * data.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, pixels, 0, pixels.Length); return pixels;
        }
        finally { bitmap.UnlockBits(data); }
    }
}
