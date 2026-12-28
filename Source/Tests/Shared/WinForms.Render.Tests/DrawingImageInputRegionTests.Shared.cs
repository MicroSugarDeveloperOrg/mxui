using MicroSugar.Mxui.WinForms.Render.Tests;
using MicroSugar.Mxui;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Size = MicroSugar.Mxui.Size;
using Point = MicroSugar.Mxui.Point;

namespace WinForms.Render.Tests;


public sealed partial class DrawingImageInputRegionTests
{
    private static DrawingImage Pixels(int width, int height, Func<int, int, byte> alpha)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++)
        { var i = (y * width + x) * 4; pixels[i] = 255; pixels[i + 3] = alpha(x, y); }
        return DrawingImage.FromRgba32(width, height, pixels);
    }
    private static void Paint(DrawingScene scene) => DrawingOffscreenRenderer.Render(scene.CreateRenderer(), new WinFormsDrawingSnapshotBackend(), new(new Size(200, 200)));
}
