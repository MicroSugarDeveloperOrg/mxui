using System.Collections.Concurrent;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>3D phase 4 on the shared GPU compositor (Android, Linux GTK): sampled frames carry the projection and the GLES
/// clip matrix reproduces the shared homography after the GPU's perspective divide.</summary>
[TestClass, DoNotParallelize]
public sealed class GpuIndependentCompositionProjectionTests
{
    [TestMethod]
    public void HeldFlipFrameCarriesTheProjectionAndItsClipMatrixMatchesTheHomography()
    {
        var host = new Host(); var gpu = new Presenter(); var callbacks = new ConcurrentQueue<Action>();
        using var feature = new GpuIndependentCompositionFeature(host, "projection worker", () => gpu,
            (info, _) => new byte[checked(info.PixelWidth * info.PixelHeight * 4)], callbacks.Enqueue);
        var capabilities = feature.IndependentCapabilities;
        Assert.IsTrue(capabilities.SupportsExact(new(CompositionVisual.RotationAngleYProperty, 0, 40, TimeSpan.FromSeconds(1), CompositionEasing.EaseInOut)));
        Assert.AreEqual(IndependentCompositionGroupGuarantees.ExactProjection, feature.GroupGuarantees & IndependentCompositionGroupGuarantees.ExactProjection);
        var bounds = new Rect(10, 20, 80, 60); var center = new Point(40, 30);
        using var layer = feature.CreateLayer(bounds, _ => { });
        IndependentDoubleAnimation Curve(CompositionProperty<double> property, double from, double to) => new(property, from, to, TimeSpan.FromMilliseconds(30), holdFinalValue: true);
        using var group = ((IIndependentCompositionGroupLayer)layer).StartAnimationGroup(new(new[]
        {
            Curve(CompositionVisual.RotationAngleYProperty, 0, 40), Curve(CompositionVisual.RotationAngleXProperty, 0, 0),
            Curve(CompositionVisual.PerspectiveDepthProperty, 200, 200), Curve(CompositionVisual.CenterPointXProperty, center.X, center.X),
            Curve(CompositionVisual.CenterPointYProperty, center.Y, center.Y), Curve(CompositionVisual.OffsetXProperty, 5, 5),
        }, new IndependentCompositionBaseline[]
        {
            new(CompositionVisual.RotationAngleYProperty, 0), new(CompositionVisual.RotationAngleXProperty, 0), new(CompositionVisual.PerspectiveDepthProperty, 200),
            new(CompositionVisual.CenterPointXProperty, center.X), new(CompositionVisual.CenterPointYProperty, center.Y), new(CompositionVisual.OffsetXProperty, 5),
        }));
        Assert.IsTrue(SpinWait.SpinUntil(() => { while (callbacks.TryDequeue(out var callback)) callback(); return group.IsCompleted; }, 5000), "The flip completes.");
        Assert.IsTrue(SpinWait.SpinUntil(() => gpu.Last is { RotationAngleY: 40 }, 5000), "The held frame reaches the presenter.");
        var frame = gpu.Last!.Value;
        Assert.IsTrue(frame.IsProjected); Assert.AreEqual(200, frame.PerspectiveDepth); Assert.AreEqual(center.X, frame.CenterX); Assert.AreEqual(5, frame.OffsetX);
        // Input follows the presented plane: the submitted frame reports the homography the presenter drew.
        Assert.IsTrue(SpinWait.SpinUntil(() => ((IIndependentCompositionPresentationLayer)layer).TryGetPresentation(out var p) && p.Projection is not null, 5000));
        ((IIndependentCompositionPresentationLayer)layer).TryGetPresentation(out var presented);
        Assert.IsTrue(presented.Projection!.Value.TryTransformPoint(new Point(20, 10), out var shownPoint));
        Assert.IsTrue(frame.LayerTransform.TryTransformPoint(new Point(20, 10), out var drawnPoint));
        Assert.AreEqual(drawnPoint, shownPoint);
        var homography = IndependentCompositionProjection.Compute(0, 40, 200, center);
        Span<float> matrix = stackalloc float[9];
        GpuCompositionLayerFrame.ClipMatrix(frame.LayerTransform, new Rect(0, 0, bounds.Width, bounds.Height), host.Info.LogicalSize, matrix);
        foreach (var (u, v) in new[] { (0d, 0d), (1d, 0d), (0d, 1d), (1d, 1d), (.5, .25) })
        {
            // GLES: p = M · (u, v, 1), clip (p.x, p.y, 0, p.z), then the perspective divide to NDC and the viewport to DIPs.
            var x = matrix[0] * u + matrix[3] * v + matrix[6]; var y = matrix[1] * u + matrix[4] * v + matrix[7]; var w = matrix[2] * u + matrix[5] * v + matrix[8];
            var device = new Point((x / w + 1) / 2 * host.Info.LogicalSize.Width, (1 - y / w) / 2 * host.Info.LogicalSize.Height);
            Assert.IsTrue(homography.TryTransformPoint(new Point(u * bounds.Width, v * bounds.Height), out var expected));
            Assert.AreEqual(bounds.X + 5 + expected.X, device.X, 1e-3, $"x at ({u}, {v})"); Assert.AreEqual(bounds.Y + expected.Y, device.Y, 1e-3, $"y at ({u}, {v})");
        }
    }

    private sealed class Host : IRenderSurfaceHost, IRenderSurface
    {
        public IRenderSurface Surface => this; public IPlatformView PlatformView => null!;
        public bool IsVisible { get; private set; } = true; public bool IsAvailable => IsVisible;
        public RenderSurfaceInfo Info { get; } = new(new Size(160, 120), 160, 120, 1, 1);
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => null;
        public void SetFrame(Rect rect) { } public void RequestFrame() { } public void CancelFrame() { }
        public void Dispose() { if (!IsVisible) return; IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }
    private sealed class Presenter : IGpuCompositionPresenter
    {
        private readonly object _gate = new(); private GpuCompositionLayerFrame? _last;
        public GpuCompositionLayerFrame? Last { get { lock (_gate) return _last; } }
        public void Initialize(RenderSurfaceInfo info) { } public void Resize(RenderSurfaceInfo info) { }
        public void Upload(int id, int width, int height, byte[] pixels) { } public void Remove(int id) { }
        public void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info) { if (count > 0) lock (_gate) _last = layers[0]; }
        public void Dispose() { }
    }
}
