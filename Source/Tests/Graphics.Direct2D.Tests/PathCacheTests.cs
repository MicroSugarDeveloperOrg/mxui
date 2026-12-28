using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class PathCacheTests
{
    [TestMethod]
    public void ActivePathClipSurvivesCacheEvictionUntilFrameCloses()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            using (frame.Context.Save())
            {
                ((IPathClipDrawingContext)frame.Context).ClipPath(Rectangle(8, 8, 16, 16));
                // Exceed the cache's entry budget while its first geometry is an active mask.
                for (var index = 0; index < 257; index++)
                    frame.Context.FillPath(Rectangle(40 + index, 40, 1, 1), Colors.Red);
                frame.Context.FillRectangle(new Rect(0, 0, 32, 32), Colors.Green);
            }
            frame.Context.FillRectangle(new Rect(0, 0, 4, 4), Colors.Blue);
        }
        Assert.AreEqual(258L, backend.PathBuildCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(Colors.Green.G, pixels[(16 * 32 + 16) * 4 + 1]);
        Assert.AreEqual(255, pixels[(16 * 32 + 16) * 4 + 3]);
        Assert.AreEqual(0, pixels[(6 * 32 + 6) * 4 + 3]);
        Assert.AreEqual(255, pixels[0], "Restoring the clip must leave the parent context usable.");
    }

    [TestMethod]
    public void FillRuleRemainsPartOfCachedGeometryKey()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        var path = new DrawingPathBuilder()
            .MoveTo(0, 0).LineTo(32, 0).LineTo(32, 32).LineTo(0, 32).Close()
            .MoveTo(8, 8).LineTo(24, 8).LineTo(24, 24).LineTo(8, 24).Close().Build();
        foreach (var rule in new[] { DrawingFillRule.NonZero, DrawingFillRule.EvenOdd })
        {
            using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
                frame.Context.FillPath(path, Colors.Red, rule);
            var pixels = GpuPixelProbe.Read(device, output!);
            Assert.AreEqual(rule == DrawingFillRule.NonZero ? 255 : 0, pixels[(16 * 32 + 16) * 4 + 3]);
        }
        Assert.AreEqual(2L, backend.PathBuildCount);
    }

    private sealed class MutablePath : IDrawingPath
    {
        public IReadOnlyList<DrawingPathCommand> Commands { get; set; } = Array.Empty<DrawingPathCommand>();
    }

    [TestMethod]
    public void MutablePathsRebuildAndInvalidArgumentsKeepTheirExceptionContract()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        var path = new MutablePath();
        for (var index = 0; index < 2; index++)
        {
            path.Commands = Rectangle(index * 16, 0, 8, 8).Commands;
            using var frame = backend.BeginGpuDraw(info, new(index + 1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.ThrowsExactly<ArgumentNullException>(() => frame.Context.FillPath(null!, Colors.Red));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.Context.FillPath(path, Colors.Red, (DrawingFillRule)99));
            frame.Context.FillPath(path, Colors.Red);
        }
        Assert.AreEqual(2L, backend.PathBuildCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(0, pixels[(4 * 32 + 4) * 4 + 3]);
        Assert.AreEqual(255, pixels[(4 * 32 + 20) * 4 + 2]);
    }

    private static DrawingPath Rectangle(double x, double y, double width, double height)
        => new DrawingPathBuilder().MoveTo(x, y).LineTo(x + width, y)
            .LineTo(x + width, y + height).LineTo(x, y + height).Close().Build();
}
