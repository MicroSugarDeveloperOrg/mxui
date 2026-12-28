using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Direct2D;
using Brush = MicroSugar.Mxui.Media.Brush;

namespace MicroSugar.Mxui.Graphics.Tests;

[TestClass]
public sealed class RoundedRectangleTests
{
    [TestMethod]
    [DataRow(2d, false)]
    [DataRow(3d, false)]
    [DataRow(2d, true)]
    [DataRow(3d, true)]
    public void GradientsPreserveTransformedClipAtHighDpiAndReleaseTarget(double scaleY, bool radial)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 64, (int)(32 * scaleY), 2, scaleY, 1);
        Brush brush = radial ? new RadialGradientBrush(Colors.Red, Colors.Blue) : new LinearGradientBrush(Colors.Red, Colors.Blue);
        IRoundedRectangleDrawingContext? saved = null;
        for (var index = 0; index < 10; index++)
        using (var frame = backend.BeginGpuDraw(info, new(index + 1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            saved = (IRoundedRectangleDrawingContext)frame.Context;
            using (frame.Context.Save())
            {
                frame.Context.ConcatTransform(DrawingTransform.Translation(4, 4));
                frame.Context.ClipRectangle(new Rect(0, 0, 12, 24));
                Assert.IsTrue(saved.TryFillRoundedRectangle(new Rect(0, 0, 24, 24), new CornerRadius(100), brush));
            }
            Assert.IsTrue(saved.TryFillRoundedRectangle(new Rect(0, 0, 2, 2), CornerRadius.Zero, new SolidColorBrush(Colors.Green)));
        }
        Assert.AreEqual(0L, backend.PathBuildCount);
        Assert.AreEqual(1L, backend.FrameAllocationCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        var center = ((int)(16 * scaleY) * 64 + 24) * 4;
        Assert.AreEqual(255, pixels[center + 3]);
        Assert.IsTrue(pixels[center + 2] > pixels[center], "The gradient must retain its local brush coordinates.");
        Assert.AreEqual(0, pixels[((int)(4 * scaleY) * 64 + 8) * 4 + 3], "The clamped rounded corner must stay empty.");
        Assert.AreEqual(0, pixels[((int)(16 * scaleY) * 64 + 40) * 4 + 3], "The translated clip must still apply at high DPI.");
        Assert.AreEqual(Colors.Green.G, pixels[1], "The parent transform and clip must be restored.");
        Assert.ThrowsExactly<ObjectDisposedException>(() => saved!.TryFillRoundedRectangle(new Rect(0, 0, 2, 2), CornerRadius.Zero, brush));
        backend.Dispose();
        Assert.AreEqual(0L, device.AllocatedSurfaceBytes);
        Assert.IsFalse(device.IsDisposed, "The injected device is borrowed.");
    }

    [TestMethod]
    [DataRow(0d)]
    [DataRow(100d)]
    public void NativeStrokeIsCenteredHollowAndClampsRadius(double radius)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 64, 64, 2, 2, 1);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = (IRoundedRectangleDrawingContext)frame.Context;
            Assert.IsFalse(context.TryStrokeRoundedRectangle(new Rect(0, 0, 32, 32), new CornerRadius(1, 2, 3, 4), Colors.Blue, 2));
            Assert.IsTrue(context.TryStrokeRoundedRectangle(new Rect(4, 4, 24, 24), new CornerRadius(radius), Colors.Red, 2));
        }
        Assert.AreEqual(0L, backend.PathBuildCount);
        var pixels = GpuPixelProbe.Read(device, output!);
        Assert.AreEqual(0, pixels[(32 * 64 + 32) * 4 + 3], "Stroke must leave its center unfilled.");
        Assert.AreEqual(255, pixels[(7 * 64 + 32) * 4 + 2], "Half of the stroke must extend outside the bounds.");
        Assert.AreEqual(255, pixels[(8 * 64 + 32) * 4 + 3]);
        Assert.AreEqual(0, pixels[(2 * 64 + 32) * 4 + 3]);
        Assert.AreEqual(radius == 0 ? 255 : 0, pixels[(8 * 64 + 8) * 4 + 3]);
    }

    [TestMethod]
    [DataRow(0d)]
    [DataRow(-4d)]
    public void ZeroAndNegativeRadiusStrokePreserveOrdinaryPathRoundJoins(double radius)
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        var bounds = new Rect(8, 8, 16, 16);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
            Assert.IsTrue(((IRoundedRectangleDrawingContext)frame.Context).TryStrokeRoundedRectangle(bounds, new CornerRadius(radius), Colors.Red, 6));
        var native = GpuPixelProbe.Read(device, output!);
        using (var frame = backend.BeginGpuDraw(info, new(2, TimeSpan.Zero, TimeSpan.Zero)))
            frame.Context.StrokePath(DrawingRoundedRectangle.GetPath(bounds, new CornerRadius(radius)), Colors.Red, 6);
        CollectionAssert.AreEqual(GpuPixelProbe.Read(device, output!), native, "Square-corner native strokes must use the same round joins as path fallback.");
    }

    private sealed class UnsupportedBrush : Brush
    {
        protected override bool EqualsCore(Brush other) => ReferenceEquals(this, other);
        protected override int GetHashCodeCore() => 0;
    }

    [TestMethod]
    public void UnsupportedAndInvalidInputsDoNotDrawAndEmptyBoundsAreSuccessfulNoOps()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        var bounds = new Rect(0, 0, 32, 32);
        var brush = new SolidColorBrush(Colors.Red);
        using (var frame = backend.BeginGpuDraw(info, new(1, TimeSpan.Zero, TimeSpan.Zero)))
        {
            var context = (IRoundedRectangleDrawingContext)frame.Context;
            Assert.IsFalse(context.TryFillRoundedRectangle(bounds, new CornerRadius(1, 2, 3, 4), brush));
            Assert.IsFalse(context.TryFillRoundedRectangle(bounds, new CornerRadius(4), new UnsupportedBrush()));
            var outsideOrigin = new RadialGradientBrush(new Point(0.5, 0.5), 0.5, 0.5, new Point(2, 0.5),
                new GradientStop(0, Colors.Red), new GradientStop(1, Colors.Blue));
            Assert.IsFalse(context.TryFillRoundedRectangle(bounds, new CornerRadius(4), outsideOrigin));
            Assert.ThrowsExactly<ArgumentNullException>(() => context.TryFillRoundedRectangle(bounds, new CornerRadius(4), null!));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.TryFillRoundedRectangle(bounds, new CornerRadius(double.NaN), brush));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.TryFillRoundedRectangle(new Rect(0, 0, -1, 2), CornerRadius.Zero, brush));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.TryFillRoundedRectangle(new Rect(0, 0, double.MaxValue, 2), CornerRadius.Zero, brush));
            foreach (var width in new[] { 0d, -1d, double.NaN, double.PositiveInfinity })
                Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.TryStrokeRoundedRectangle(bounds, new CornerRadius(4), Colors.Red, width));
            Assert.IsTrue(context.TryFillRoundedRectangle(new Rect(0, 0, 0, 16), new CornerRadius(4), brush));
            Assert.IsTrue(context.TryStrokeRoundedRectangle(new Rect(0, 0, 16, 0), new CornerRadius(4), Colors.Red, 2));
        }
        Assert.IsTrue(GpuPixelProbe.Read(device, output!).All(value => value == 0));
        Assert.AreEqual(0L, backend.PathBuildCount);
    }

    private sealed class Surface(Direct2DGpuDrawingBackend drawing, RenderSurfaceInfo info) : IRenderSurface
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => drawing as TFeature;
    }

    [TestMethod]
    public void DrawingControlUsesPathFallbackForUnequalCorners()
    {
        using var device = new Direct3D11Device();
        IGpuSurfaceLease? output = null;
        using var backend = new Direct2DGpuDrawingBackend((lease, _) => output = lease, device);
        var info = new RenderSurfaceInfo(new Size(32, 32), 32, 32, 1, 1);
        using var scene = new DrawingScene(null);
        using var border = new DrawingBorder
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(0, 12, 0, 12),
            Background = new SolidColorBrush(Colors.Red)
        };
        scene.Children.Add(border);
        var renderer = scene.CreateRenderer().UseGpu2DRender();
        renderer.Attach(new Surface(backend, info)); renderer.Resize(info);
        try
        {
            scene.OnLoaded(); scene.Arrange(new Rect(info.LogicalSize));
            border.Arrange(new Rect(0, 0, 24, 24));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1L, backend.PathBuildCount);
            var pixels = GpuPixelProbe.Read(device, output!);
            Assert.AreEqual(255, pixels[3]);
            Assert.AreEqual(0, pixels[23 * 4 + 3]);
            Assert.AreEqual(0, pixels[(23 * 32) * 4 + 3]);
            Assert.AreEqual(255, pixels[(23 * 32 + 23) * 4 + 3]);
        }
        finally { renderer.Detach(); }
    }
}
