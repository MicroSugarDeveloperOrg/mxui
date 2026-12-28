using MicroSugar.Mxui.WinForms.Render.Tests;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingShapePixelTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void CompoundGradientStrokeCompositesIntersectionsOnce(bool skia)
    {
        using var shape = new DrawingPathShape { Data = DrawingGeometry.Parse("M10 10L70 70L10 70L70 10"),
            Stroke = new LinearGradientBrush(new[]
            { new GradientStop(0, MicroSugar.Mxui.Media.Color.FromArgb(128, 255, 0, 0)),
                new GradientStop(1, MicroSugar.Mxui.Media.Color.FromArgb(128, 0, 0, 255)) }),
            StrokeThickness = 16, StrokeLineJoin = DrawingLineJoin.Bevel };
        shape.Arrange(new Rect(0, 0, 80, 80));
        if (skia)
        {
            using var session = SecondEngine.CreateSession(80, 80); shape.Draw(session.Context);
            Assert.AreEqual(128, SecondEngine.Pixels(session)![(40 * 80 + 40) * 4 + 3]);
        }
        else
        {
            using var bitmap = new Bitmap(80, 80); using var graphics = Graphics.FromImage(bitmap);
            using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(80, 80), 80, 80, 1, 1), () => { });
            shape.Draw(session.Context); Assert.AreEqual(128, bitmap.GetPixel(40, 40).A);
        }
        Assert.IsTrue(shape.ContainsPoint(new Point(40, 40)));
    }
    [TestMethod]
    [DataRow(SecondEngine.On, false)] [DataRow(SecondEngine.On, true)]
    public void GeometryClipMasksSubtreeAndEffectOutputWithoutLeakingToSibling(bool skia, bool effects)
    {
        using var bitmap = new Bitmap(160, 120); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var clipped = new DrawingPanel { Width = 100, Height = 100,
            Clip = DrawingGeometry.Parse("F0 M0 0H100V100H0Z M30 30H70V70H30Z"),
            Effects = effects ? new DrawingEffectChain(new DrawingDropShadowEffect(2, 8, 0, Colors.Black)) : DrawingEffectChain.Empty };
        using var red = new DrawingRectangle { Fill = Brushes.Red, Width = 100, Height = 100 };
        using var sibling = new DrawingRectangle { Fill = Brushes.Green, Width = 20, Height = 20 };
        clipped.Children.Add(red); scene.Children.Add(clipped); scene.Children.Add(sibling);
        var info = new RenderSurfaceInfo(new Size(160, 120), 160, 120, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new BitmapSurface(graphics, info)); renderer.Resize(info);
        try
        {
            clipped.Arrange(new Rect(0, 0, 100, 100)); red.Arrange(new Rect(0, 0, 100, 100)); sibling.Arrange(new Rect(120, 0, 20, 20));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(10, 10).ToArgb());
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(50, 50).ToArgb());
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(105, 50).ToArgb());
            Assert.AreEqual(System.Drawing.Color.Green.ToArgb(), bitmap.GetPixel(130, 10).ToArgb());
            clipped.Clip = DrawingGeometry.Rectangle(new Rect(70, 0, 30, 100));
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(10, 10).ToArgb());
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(80, 10).ToArgb());
            clipped.Clip = DrawingGeometry.Parse(""); renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), bitmap.GetPixel(80, 10).ToArgb());
            clipped.Clip = null; renderer.Render(new(4, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), bitmap.GetPixel(50, 50).ToArgb());
        }
        finally { renderer.Detach(); }
    }
    private sealed class BitmapSurface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, () => { });
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void ShapesUseNativeAndSkiaExistingPathBackends(bool skia)
    {
        using var ring = new DrawingPathShape { Data = DrawingGeometry.Parse("F0 M2 2H62V62H2Z M20 20H44V44H20Z"),
            Fill = new LinearGradientBrush(new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) }) };
        using var line = new DrawingLine { StartPoint = new Point(4, 32), EndPoint = new Point(60, 32), StrokeThickness = 4,
            Stroke = new LinearGradientBrush(new[] { new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue) }) };
        ring.Arrange(new Rect(0, 0, 64, 64)); line.Arrange(new Rect(0, 0, 64, 64));
        if (skia)
        {
            using var session = SecondEngine.CreateSession(64, 64); ring.Draw(session.Context);
            var before = SecondEngine.Pixels(session)!;
            Assert.AreEqual(0, before[(32 * 64 + 32) * 4 + 3]); Assert.AreEqual(255, before[(8 * 64 + 8) * 4 + 3]);
            line.Draw(session.Context); var after = SecondEngine.Pixels(session)!;
            Assert.AreEqual(255, after[(32 * 64 + 32) * 4 + 3]);
        }
        else
        {
            using var bitmap = new Bitmap(64, 64); using var graphics = Graphics.FromImage(bitmap);
            using var session = new WinFormsDrawingSession(graphics, new RenderSurfaceInfo(new Size(64, 64), 64, 64, 1, 1), () => { });
            ring.Draw(session.Context);
            Assert.AreEqual(0, bitmap.GetPixel(32, 32).A); Assert.AreEqual(255, bitmap.GetPixel(8, 8).A);
            line.Draw(session.Context); Assert.AreEqual(255, bitmap.GetPixel(32, 32).A);
        }
        Assert.IsFalse(ring.ContainsPoint(new Point(32, 32))); Assert.IsTrue(line.ContainsPoint(new Point(32, 32)));
    }
}
