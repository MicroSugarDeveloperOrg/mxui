using System.Drawing;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Color = MicroSugar.Mxui.Media.Color;
using Point = MicroSugar.Mxui.Point;
using Size = MicroSugar.Mxui.Size;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// GDI+ linear brushes have no clamp mode and tile past their axis. Pad gradients must keep the end colours on every
/// part of the fill that lies before or after the axis, including under rotation and an outer Graphics.Transform.
/// </summary>
[TestClass]
public partial class GdiLinearGradientPadTests
{
    private static readonly Color First = Color.FromHtml("#1677FF");
    private static readonly Color Last = Color.FromHtml("#95DE64");

    [TestMethod]
    public void RotatedPadGradientKeepsEndColoursBeyondBothAxisEnds()
    {
        // Same geometry as the SVG sample: an axis of half the box, rotated 20 degrees about the centre.
        double c = Math.Cos(20 * Math.PI / 180) * .25, s = Math.Sin(20 * Math.PI / 180) * .25;
        var brush = new LinearGradientBrush(new Point(.5 - c, .5 - s), new Point(.5 + c, .5 + s),
            new GradientStop(0, First), new GradientStop(1, Last));
        using var target = new Bitmap(240, 240);
        using var graphics = Graphics.FromImage(target);
        using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(240, 240), 240, 240, 1, 1), () => { }))
            ((IBrushDrawingContext)session.Context).FillRectangle(new Rect(20, 20, 200, 200), brush);
        AssertColor(First, target, 30, 30, "t = -0.62");
        AssertColor(First, target, 30, 210, "t = -0.04");
        AssertColor(Last, target, 210, 210, "t = 1.62");
        AssertColor(Last, target, 210, 30, "t = 1.04");
        AssertColor(Lerp(.5), target, 120, 120, "t = 0.5", 3);
    }

    [TestMethod]
    public void InteriorPadAxisPadsBothSidesIncludingStopsInsideTheAxis()
    {
        var full = new LinearGradientBrush(new Point(.25, .5), new Point(.75, .5), new GradientStop(0, First), new GradientStop(1, Last));
        var inset = new LinearGradientBrush(new Point(.25, .5), new Point(.75, .5), new GradientStop(.2, First), new GradientStop(.8, Last));
        using var target = new Bitmap(200, 100);
        using var graphics = Graphics.FromImage(target);
        using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(200, 100), 200, 100, 1, 1), () => { }))
        {
            var context = (IBrushDrawingContext)session.Context;
            context.FillRectangle(new Rect(0, 0, 200, 50), full);
            var path = new DrawingPathBuilder().AddRectangle(new Rect(0, 50, 200, 50)).Build();
            context.FillPath(path, new Rect(0, 50, 200, 50), inset);
        }
        foreach (var y in new[] { 25, 75 })
        {
            AssertColor(First, target, 2, y, $"left edge, row {y}");
            AssertColor(First, target, 40, y, $"before the axis, row {y}");
            AssertColor(Last, target, 160, y, $"after the axis, row {y}");
            AssertColor(Last, target, 197, y, $"right edge, row {y}");
            AssertColor(Lerp(.5), target, 100, y, $"axis midpoint, row {y}", 3);
        }
        AssertColor(First, target, 58, 75, "inside the axis, before the first stop");
        AssertColor(Last, target, 142, 75, "inside the axis, after the last stop");
    }

    [TestMethod]
    public void PadGradientUnderGraphicsTransformAndDpiUsesTheTransformedFill()
    {
        var brush = new LinearGradientBrush(new Point(.3, .5), new Point(.7, .5), new GradientStop(0, First), new GradientStop(1, Last));
        var rotation = DrawingTransform.Translation(80, 80).Concat(DrawingTransform.Rotation(30 * Math.PI / 180)).Concat(DrawingTransform.Translation(-60, -60));
        using var target = new Bitmap(320, 320);
        using var graphics = Graphics.FromImage(target);
        using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(160, 160), 320, 320, 2, 2), () => { }))
        {
            var context = (IBrushDrawingContext)session.Context;
            context.ConcatTransform(rotation);
            var path = new DrawingPathBuilder().AddRectangle(new Rect(10, 10, 100, 100)).Build();
            context.FillPath(path, new Rect(10, 10, 100, 100), brush);
        }
        void At(double x, double y, Color expected, string label, int tolerance = 1)
        {
            var device = rotation.TransformPoint(new Point(x, y));
            AssertColor(expected, target, (int)(device.X * 2), (int)(device.Y * 2), label, tolerance);
        }
        At(15, 60, First, "t = -0.63");
        At(15, 105, First, "t = -0.63, lower corner");
        At(105, 15, Last, "t = 1.63, upper corner");
        At(105, 60, Last, "t = 1.63");
        At(60, 60, Lerp(.5), "t = 0.5", 3);
    }

    [TestMethod]
    public void NarrowPadAxisInAWideFillKeepsItsInterpolation()
    {
        // The native axis grows to about 25 times the brush axis here; the defined part must still interpolate smoothly.
        var brush = new LinearGradientBrush(new Point(.48, .5), new Point(.52, .5), new GradientStop(0, First), new GradientStop(1, Last));
        using var target = new Bitmap(1000, 20);
        using var graphics = Graphics.FromImage(target);
        using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(1000, 20), 1000, 20, 1, 1), () => { }))
            ((IBrushDrawingContext)session.Context).FillRectangle(new Rect(0, 0, 1000, 20), brush);
        AssertColor(First, target, 1, 10, "left edge");
        AssertColor(First, target, 478, 10, "just before the axis");
        AssertColor(Last, target, 521, 10, "just after the axis");
        AssertColor(Last, target, 998, 10, "right edge");
        foreach (var x in new[] { 485, 490, 495, 500, 505, 510, 515 })
        {
            var t = (x + .5 - 480) / 40;
            AssertColor(Lerp(t), target, x, 10, $"t = {t:0.000}", 4);
        }
    }

    [TestMethod]
    public void RepeatAndReflectKeepTheirPeriodsBeyondTheAxis()
    {
        foreach (var method in new[] { GradientSpreadMethod.Repeat, GradientSpreadMethod.Reflect })
        {
            var brush = new LinearGradientBrush(new Point(.25, .5), new Point(.5, .5), new GradientStop(0, First), new GradientStop(1, Last)) { SpreadMethod = method };
            using var target = new Bitmap(200, 40);
            using var graphics = Graphics.FromImage(target);
            using (var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(200, 40), 200, 40, 1, 1), () => { }))
                ((IBrushDrawingContext)session.Context).FillRectangle(new Rect(0, 0, 200, 40), brush);
            foreach (var x in new[] { 20, 75, 135, 185 })
            {
                var t = (x + .5 - 50) / 50;
                AssertColor(Lerp(GradientSpread.Map(t, method)), target, x, 20, $"{method} at t = {t:0.00}", 6);
            }
        }
    }

    private static Color Lerp(double t) => Color.FromArgb(255,
        (byte)Math.Round(First.R + (Last.R - First.R) * t), (byte)Math.Round(First.G + (Last.G - First.G) * t),
        (byte)Math.Round(First.B + (Last.B - First.B) * t));

    private static void AssertColor(Color expected, Bitmap target, int x, int y, string label, int tolerance = 1)
    {
        var actual = target.GetPixel(x, y);
        var ok = actual.A == 255 && Math.Abs(actual.R - expected.R) <= tolerance &&
            Math.Abs(actual.G - expected.G) <= tolerance && Math.Abs(actual.B - expected.B) <= tolerance;
        Assert.IsTrue(ok, $"{label} at ({x},{y}): expected #{expected.R:X2}{expected.G:X2}{expected.B:X2}, actual #{actual.R:X2}{actual.G:X2}{actual.B:X2} (A={actual.A}).");
    }
}
