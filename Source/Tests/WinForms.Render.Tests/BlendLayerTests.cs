using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Brush = MicroSugar.Mxui.Media.Brush;
using Color = MicroSugar.Mxui.Media.Color;
using Point = MicroSugar.Mxui.Point;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Visual and brush phase 2: element BlendMode and OpacityMask through blend layers.</summary>
[TestClass]
public class BlendLayerTests
{
    private static (DrawingBorder Back, DrawingBorder Front) Stack(AntDesignInputTests.InputRasterFixture fixture, Brush front)
    {
        var back = new DrawingBorder { Width = 200, Height = 100, Background = new SolidColorBrush(Color.FromRgb(255, 255, 0)),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        var child = new DrawingBorder { Width = 200, Height = 100, Background = front };
        back.Child = child;
        fixture.Scene.Children.Add(back);
        return (back, child);
    }

#if MXUI_TEST_SKIA // GDI+ has no blend modes.
    [TestMethod]
    [DataRow(true)]
    public void MultiplyBlendsWithTheBackdrop(bool skia)
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(skia, dpi: 1);
        var (_, front) = Stack(fixture, new SolidColorBrush(Color.FromRgb(0, 255, 255)));
        fixture.Paint();
        var plain = fixture.Bitmap.GetPixel(100, 50);
        Assert.IsTrue(plain.R < 40 && plain.G > 220 && plain.B > 220, $"Source-over shows cyan: {plain}");
        front.BlendMode = DrawingBlendMode.Multiply;
        fixture.Paint();
        var multiplied = fixture.Bitmap.GetPixel(100, 50);
        Assert.IsTrue(multiplied.R < 40 && multiplied.G > 220 && multiplied.B < 40, $"Yellow x cyan = green: {multiplied}");
    }
#endif

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void OpacityMaskUsesTheBrushAlpha(bool skia)
    {
        using var fixture = new AntDesignInputTests.InputRasterFixture(skia, dpi: 1);
        var (_, front) = Stack(fixture, new SolidColorBrush(Color.FromRgb(255, 0, 0)));
        front.OpacityMask = new LinearGradientBrush(new Point(0, .5), new Point(1, .5),
            new GradientStop(0, Color.FromArgb(255, 0, 0, 0)), new GradientStop(.5, Color.FromArgb(255, 0, 0, 0)),
            new GradientStop(.5, Color.FromArgb(0, 0, 0, 0)), new GradientStop(1, Color.FromArgb(0, 0, 0, 0)));
        fixture.Paint();
        var opaque = fixture.Bitmap.GetPixel(40, 50); var masked = fixture.Bitmap.GetPixel(160, 50);
        Assert.IsTrue(opaque.R > 220 && opaque.G < 40, $"The opaque half shows the element: {opaque}");
        Assert.IsTrue(masked.R > 220 && masked.G > 220 && masked.B < 40, $"The transparent half shows the yellow backdrop: {masked}");
    }

    [TestMethod]
    public void GdiBlendsOverTheWindowFallBackToSourceOver()
    {
        // GDI+ cannot read the window target, so an element blend there draws source-over (masks still work, see above).
        using var fixture = new AntDesignInputTests.InputRasterFixture(skia: false, dpi: 1);
        var (_, front) = Stack(fixture, new SolidColorBrush(Color.FromRgb(0, 255, 255)));
        front.BlendMode = DrawingBlendMode.Multiply;
        fixture.Paint();
        var pixel = fixture.Bitmap.GetPixel(100, 50);
        Assert.IsTrue(pixel.R < 40 && pixel.G > 220 && pixel.B > 220, $"Unsupported blend draws source-over: {pixel}");
    }
}
