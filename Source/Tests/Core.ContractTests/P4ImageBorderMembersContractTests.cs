using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4 small members: Image StretchDirection; Border BackgroundSizing.</summary>
[TestClass]
public class P4ImageBorderMembersContractTests
{
    [TestMethod]
    public void StretchDirectionLimitsTheScale()
    {
        var brush = new ImageBrush(ImageSource.FromFile("unused.png"), ImageStretch.Uniform);
        var both = ImageProjection.Project(brush, new Size(50, 50), new Size(200, 200), StretchDirection.Both);
        Assert.AreEqual(200, both.DestRectPx.Width, 0.01);
        var down = ImageProjection.Project(brush, new Size(50, 50), new Size(200, 200), StretchDirection.DownOnly);
        Assert.AreEqual(50, down.DestRectPx.Width, 0.01, "DownOnly never enlarges.");
        Assert.AreEqual(75, down.DestRectPx.X, 0.01, "Still centered.");
        var up = ImageProjection.Project(brush, new Size(400, 400), new Size(200, 200), StretchDirection.UpOnly);
        Assert.AreEqual(400, up.DestRectPx.Width, 0.01, "UpOnly never shrinks.");
        using var view = new DrawingImageView { StretchDirection = StretchDirection.DownOnly };
        Assert.AreEqual(StretchDirection.DownOnly, view.StretchDirection);
    }

    [TestMethod]
    [DataRow(BackgroundSizing.OuterBorderEdge, 3, true)]
    [DataRow(BackgroundSizing.InnerBorderEdge, 7, false)]
    [DataRow(BackgroundSizing.InnerBorderEdge, 15, true)]
    [DataRow(BackgroundSizing.CenterBorder, 3, false)]
    [DataRow(BackgroundSizing.CenterBorder, 7, true)]
    public void BackgroundSizingSetsWhereTheFillStarts(BackgroundSizing sizing, int at, bool filled)
    {
        using var border = new DrawingBorder { Background = new SolidColorBrush(Colors.Red), BorderThickness = 10,
            BorderBrush = new SolidColorBrush(Colors.Transparent), BackgroundSizing = sizing };
        border.Arrange(new Rect(0, 0, 40, 40));
        var pixels = TestSnapshots.Capture(40, 40, ctx => border.Draw(ctx)).CopyRgba32Pixels();
        var alpha = pixels[(at * 40 + at) * 4 + 3];
        Assert.AreEqual(filled, alpha > 200, $"{sizing} at {at}: alpha {alpha}");
    }

    [TestMethod]
    [DataRow(0d)]
    [DataRow(8d)]
    public void NonUniformBorderThicknessPaintsFourIndependentSides(double cornerRadius)
    {
        using var border = new DrawingBorder
        {
            Background = new SolidColorBrush(Colors.Red),
            BorderBrush = new SolidColorBrush(Colors.Blue),
            BorderThickness = new Thickness(4, 8, 12, 6),
            CornerRadius = new CornerRadius(cornerRadius),
            BackgroundSizing = BackgroundSizing.InnerBorderEdge
        };
        border.Arrange(new Rect(0, 0, 60, 60));
        var pixels = TestSnapshots.Capture(60, 60, ctx => border.Draw(ctx)).CopyRgba32Pixels();
        static (byte R, byte G, byte B, byte A) Pixel(byte[] buf, int x, int y)
        {
            var i = (y * 60 + x) * 4;
            return (buf[i], buf[i + 1], buf[i + 2], buf[i + 3]);
        }
        static void AssertBlue(byte[] buf, int x, int y, string edge)
        {
            var p = Pixel(buf, x, y);
            Assert.IsTrue(p.B > 200 && p.R < 30 && p.A > 200, $"{edge} ({x},{y}) expected blue, got ({p.R},{p.G},{p.B},{p.A})");
        }
        static void AssertRed(byte[] buf, int x, int y, string edge)
        {
            var p = Pixel(buf, x, y);
            Assert.IsTrue(p.R > 200 && p.B < 30 && p.A > 200, $"{edge} ({x},{y}) expected red, got ({p.R},{p.G},{p.B},{p.A})");
        }
        AssertBlue(pixels, 2, 30, "left");
        AssertRed(pixels, 6, 30, "inside-left");
        AssertBlue(pixels, 30, 4, "top");
        AssertRed(pixels, 30, 10, "inside-top");
        AssertBlue(pixels, 54, 30, "right");
        AssertRed(pixels, 46, 30, "inside-right");
        AssertBlue(pixels, 30, 56, "bottom");
        AssertRed(pixels, 30, 51, "inside-bottom");
    }

    [TestMethod]
    public void NonUniformBorderThicknessClipsChildToFourSideInnerBounds()
    {
        using var child = new DrawingBorder
        {
            Background = new SolidColorBrush(Colors.Lime),
            Margin = new Thickness(-12)
        };
        using var border = new DrawingBorder
        {
            BorderBrush = new SolidColorBrush(Colors.Transparent),
            BorderThickness = new Thickness(4, 8, 12, 6),
            CornerRadius = new CornerRadius(8),
            ClipToBounds = true,
            Child = child
        };
        using var scene = new DrawingScene(null) { Content = border };
        var renderer = scene.CreateRenderer();
        var pixels = TestSnapshots.Capture(60, 60, ctx =>
        {
            var surface = new ClipTestSurface(ctx);
            renderer.Attach(surface);
            renderer.Resize(surface.Info);
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        }).CopyRgba32Pixels();
        Assert.AreEqual(0, pixels[(30 * 60 + 2) * 4 + 3], "Left border strip is clipped.");
        Assert.AreEqual(0, pixels[(4 * 60 + 30) * 4 + 3], "Top border strip is clipped.");
        Assert.AreEqual(0, pixels[(30 * 60 + 54) * 4 + 3], "Right border strip is clipped.");
        Assert.AreEqual(0, pixels[(56 * 60 + 30) * 4 + 3], "Bottom border strip is clipped.");
        Assert.IsTrue(pixels[(30 * 60 + 25) * 4 + 1] > 200, "Inner content area renders child.");
    }

    private sealed class ClipTestSurface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(60, 60), 60, 60, 1, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new ClipTestSession(drawing);
        private sealed class ClipTestSession(IDrawingContext context) : IDrawingSession
        {
            public IDrawingContext Context => context;
            public void Dispose() { }
        }
    }
}
