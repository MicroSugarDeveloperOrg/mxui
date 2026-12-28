using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Brushes = MicroSugar.Mxui.Media.Brushes;
using Colors = MicroSugar.Mxui.Media.Colors;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public class GdiRoundedCornerTests
{
    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void ThirdPartyPaintersAndDifferentChromeContoursKeepContentClipped(bool differentChrome)
    {
        using var image = new Bitmap(120, 100); using var graphics = Graphics.FromImage(image);
        graphics.Clear(System.Drawing.Color.White);
        var info = new RenderSurfaceInfo(new Size(120, 100), 120, 100, 1, 1, 1);
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var canvas = new DrawingCanvas();
        using DrawingBorder border = differentChrome ? new SquareChromeBorder() : new FullContentBorder();
        border.Width = 80; border.Height = 60; border.CornerRadius = new CornerRadius(14); border.Background = Brushes.Black;
        DrawingCanvas.SetLeft(border, 10); DrawingCanvas.SetTop(border, 10);
        scene.Children.Add(canvas); canvas.Children.Add(border);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(graphics, info)); renderer.Resize(info);
        try
        {
            canvas.Arrange(new Rect(info.LogicalSize)); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(System.Drawing.Color.White.ToArgb(), image.GetPixel(10, 10).ToArgb());
            Assert.AreEqual(System.Drawing.Color.Blue.ToArgb(), image.GetPixel(50, 40).ToArgb());
        }
        finally { renderer.Detach(); }
    }
    private class FullContentBorder : DrawingBorder
    {
        protected override void OnDraw(IDrawingContext context) => context.FillRectangle(new Rect(0, 0, LayoutRect.Width, LayoutRect.Height), Colors.Blue);
    }
    private sealed class SquareChromeBorder : FullContentBorder
    {
        protected override CornerRadius ChromeCornerRadius => new(0);
    }

    [TestMethod]
    [DataRow(1d, false), DataRow(1.25d, false), DataRow(1.5d, false), DataRow(2d, false)]
    [DataRow(1.25d, true), DataRow(2d, true)]
    public void RoundedChromeKeepsNativeAntialiasCoverageAndStillClipsChildren(double scale, bool nonuniform)
    {
        var corners = nonuniform ? new CornerRadius(4, 12, 20, 8) : new CornerRadius(12);
        var info = new RenderSurfaceInfo(new Size(110, 110), (int)(110 * scale), (int)(110 * scale), scale, scale, 1);
        using var reference = new Bitmap(info.PixelWidth, info.PixelHeight);
        using (var graphics = Graphics.FromImage(reference))
        {
            graphics.Clear(System.Drawing.Color.White);
            using var session = new WinFormsDrawingSession(graphics, info, () => { });
            session.ClipRectangle(new Rect(12, 12, 80, 70));
            session.FillPath(DrawingRoundedRectangle.GetPath(new Rect(12, 12, 80, 70), corners), Colors.Black);
        }
        using var actual = new Bitmap(info.PixelWidth, info.PixelHeight);
        using var target = Graphics.FromImage(actual);
        target.Clear(System.Drawing.Color.White);
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var canvas = new DrawingCanvas();
        using var border = new DrawingBorder { Width = 80, Height = 70, Background = Brushes.Black, CornerRadius = corners, BorderThickness = 0 };
        DrawingCanvas.SetLeft(border, 12); DrawingCanvas.SetTop(border, 12);
        scene.Children.Add(canvas); canvas.Children.Add(border);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(target, info)); renderer.Resize(info);
        try
        {
            canvas.Arrange(new Rect(info.LogicalSize));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            for (var y = 0; y < info.PixelHeight; y++) for (var x = 0; x < info.PixelWidth; x++)
                Assert.AreEqual(reference.GetPixel(x, y), actual.GetPixel(x, y), $"AA coverage differs at {x},{y}, scale {scale}");
            scene.GetCompositionVisual(border);
            using var child = new DrawingRectangle { Fill = Brushes.Red };
            border.Child = child;
            var frame = 2;
            foreach (var opacity in new[] { 1d, .5, 1, .5, 1 })
            {
                border.Opacity = opacity;
                renderer.Render(new(frame++, TimeSpan.Zero, TimeSpan.Zero));
                renderer.Render(new(frame++, TimeSpan.Zero, TimeSpan.Zero));
                Assert.AreEqual(System.Drawing.Color.White.ToArgb(), actual.GetPixel((int)(12 * scale), (int)(12 * scale)).ToArgb(), "The child must remain clipped after opacity switches and retained replay.");
                if (opacity == 1) Assert.AreEqual(System.Drawing.Color.Red.ToArgb(), actual.GetPixel((int)(50 * scale), (int)(50 * scale)).ToArgb());
            }
            Assert.IsTrue(scene.CompositionContentReplayCount > 0);
            border.Child = null;
            var directory = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../checks/software-scroll-corners"));
            Directory.CreateDirectory(directory);
            actual.Save(Path.Combine(directory, $"gdi-scene-rounded-{scale}-{nonuniform}.png"));
        }
        finally { renderer.Detach(); }
    }

    private sealed class Surface(Graphics graphics, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() => new WinFormsDrawingSession(graphics, info, () => { });
    }
}
