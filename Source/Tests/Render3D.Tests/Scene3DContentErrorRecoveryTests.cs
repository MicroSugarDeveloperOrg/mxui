using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.ThreeD;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class Scene3DContentErrorRecoveryTests
{
    [TestInitialize]
    public void Init() => TestAppContext.EnsureInitialized();

    private sealed class NativeHost : NativeRender3DSurfaceHost
    {
        public override string Backend => "test native GPU";
        public int Submits { get; private set; }
        public int FrameRequests { get; private set; }
        public Exception? SubmitError { get; set; }
        public NativeHost() => PlatformView = new PlatformView<object>(new(), 0, Dispose);
        protected override void Submitted()
        {
            if (LatestFrame is not null && SubmitError is { } error) throw error;
            if (LatestFrame is not null) Submits++;
        }
        public void Mount() => UpdateSurface(new(640, 480), 640, 480, 1, true, true);
        public void Tick() => SurfaceFrame();
        public void FailNative(Exception error) => ReportError(error);
        public override void RequestFrame() => FrameRequests++;
        public override void SetFrame(Rect rect) { }
        protected override void DisposeNative() { }
    }

    private sealed class FakeGpuHost : IRenderSurfaceHost, IRenderSurface, IGpuScene3DSurfaceFeature, IGpuSurfacePresentationFeature
    {
        public Guid DeviceId { get; } = Guid.NewGuid();
        public GpuBackend GpuBackend => GpuBackend.Metal;
        public string TriangleBackend => "FakeGpuHost";
        public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;
        public IRenderSurface Surface => this;
        public IPlatformView PlatformView { get; }
        public bool IsAvailable { get; private set; } = true;
        public bool IsVisible { get; private set; } = true;
        public RenderSurfaceInfo Info { get; } = new(new Size(640, 480), 640, 480, 1, 1);
        public int SceneDraws { get; private set; }
        public int FrameRequests { get; private set; }
        public Exception? DrawError { get; set; }
        public event EventHandler? StateChanged;
        public event EventHandler? Frame;

        public FakeGpuHost() => PlatformView = new PlatformView<object>(new(), 0, Dispose);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;
        public bool TryPresent(IGpuSurfaceLease surface, Rect destination) => surface.IsValid;
        public IGpuSurfaceLease CreateGpuSurface(int width, int height) =>
            new GpuSurfaceLease<object>(
                new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, width, height),
                new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
        {
            if (DrawError is { } error) throw error;
            SceneDraws++;
        }
        public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent)
        {
            if (DrawError is { } error) throw error;
            SceneDraws++;
        }
        public void RequestFrame() => FrameRequests++;
        public void CancelFrame() { }
        public void SetFrame(Rect rect) { }
        public void Tick() => Frame?.Invoke(this, EventArgs.Empty);
        public void NotifyStateChanged() => StateChanged?.Invoke(this, EventArgs.Empty);
        public void Dispose() { IsAvailable = IsVisible = false; StateChanged?.Invoke(this, EventArgs.Empty); }
    }

    private static Scene3DNode AddCubeGroup(Scene3DGraph graph, string name, int count, Vector3d offset)
    {
        var cube = Mesh3DContent.CreateCube();
        var group = graph.CreateNode(name);
        for (var i = 0; i < count; i++)
        {
            var n = graph.CreateNode(name + i, group);
            n.Mesh = cube;
            n.Position = offset + new Vector3d((i % 32 - 16) * 0.05, (i / 32 - 16) * 0.05, 0);
        }
        return group;
    }

    [TestMethod]
    public void Viewport3DBatchBudgetOverflowRecoversAutomaticallyWhenSceneShrinksAndDoesNotLoopWhenUnchanged()
    {
        var host = new NativeHost();
        var handler = new RenderSurfaceHandler(host);
        var graph = new Scene3DGraph();
        var small = AddCubeGroup(graph, "small", 16, Vector3d.Zero);
        using var renderer = new NativeRender3DRenderer { Content = graph };
        using var viewport = new Viewport3D { Renderer = renderer, RenderMode = RenderMode.OnDemand };
        var failedEvents = 0;
        viewport.RenderFailed += (_, _) => failedEvents++;
        handler.SetVirtualView(viewport);
        try
        {
            host.Mount();
            host.Tick();
            Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
            Assert.AreEqual(0, failedEvents);
            Assert.IsNull(viewport.LastRenderError);

            // Exceed default 1024 batch budget.
            small.IsVisible = false;
            var big = AddCubeGroup(graph, "big", 1100, Vector3d.Zero);
            viewport.InvalidateVisual();
            host.Tick();

            Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
            Assert.AreEqual(1, failedEvents);
            Assert.IsNotNull(viewport.LastRenderError);
            StringAssert.Contains(viewport.LastRenderError!.Message, "batch budget");

            // Unchanged scene must NOT retry on repeated ticks or Continuous mode.
            var requestsBeforeIdle = host.FrameRequests;
            host.Tick();
            host.Tick();
            viewport.RenderMode = RenderMode.Continuous;
            host.Tick();
            Assert.AreEqual(requestsBeforeIdle, host.FrameRequests);
            Assert.AreEqual(1, failedEvents);
            Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);

            // Still over budget after a change -> retries ONCE, reports error again, does not loop.
            viewport.RenderMode = RenderMode.OnDemand;
            big.Position = new Vector3d(0.1, 0, 0);
            Assert.AreEqual(requestsBeforeIdle + 1, host.FrameRequests);
            host.Tick();
            Assert.AreEqual(2, failedEvents);
            Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
            var requestsAfterSecondFail = host.FrameRequests;
            host.Tick();
            Assert.AreEqual(requestsAfterSecondFail, host.FrameRequests);
            Assert.AreEqual(2, failedEvents);

            // Shrink back to small scene WITHOUT calling RetryRendering().
            big.IsVisible = false;
            small.IsVisible = true;
            viewport.InvalidateVisual();
            host.Tick();

            Assert.AreEqual(2, renderer.Diagnostics.SubmittedFrames);
            Assert.AreEqual(2, failedEvents);
            Assert.IsNull(viewport.LastRenderError);

            // Subsequent scene change renders normally.
            small.Position = new Vector3d(0.2, 0, 0);
            viewport.InvalidateVisual();
            host.Tick();
            Assert.AreEqual(3, renderer.Diagnostics.SubmittedFrames);
            Assert.IsNull(viewport.LastRenderError);
        }
        finally { handler.DisconnectHandler(); }
    }

    [TestMethod]
    public void Viewport3DInstanceStagingAndInvalidDataErrorsRecoverOnSceneCameraOrContentChange()
    {
        // 1. Instance budget exceeded -> recovers when Camera frustum-culls excess or scene shrinks.
        {
            var host = new NativeHost();
            var handler = new RenderSurfaceHandler(host);
            var graph = new Scene3DGraph(new Render3DSceneBudgets(maximumInstances: 2));
            var proto = Mesh3DContent.CreateCube();
            var instances = new[]
            {
                new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(0, 0, 0))),
                new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(1, 0, 0))),
                new MeshInstance3D(Matrix4x4d.CreateTranslation(new Vector3d(2, 0, 0)))
            };
            var node = graph.CreateNode("Instanced");
            node.InstancedMesh = new InstancedMesh3D(proto, instances);
            using var renderer = new NativeRender3DRenderer { Content = graph };
            using var viewport = new Viewport3D { Renderer = renderer };
            var failed = 0;
            viewport.RenderFailed += (_, _) => failed++;
            handler.SetVirtualView(viewport);
            try
            {
                host.Mount();
                host.Tick();
                Assert.AreEqual(1, failed);
                StringAssert.Contains(viewport.LastRenderError!.Message, "instance budget");

                // Change Camera so the instanced meshes are behind the camera (frustum culled) -> auto-retries without RetryRendering().
                renderer.Camera = new Camera3D(new Vector3(0, 0, -20), new Vector3(0, 0, -30), Vector3.UnitY);
                host.Tick();
                Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
                Assert.IsNull(viewport.LastRenderError);
            }
            finally { handler.DisconnectHandler(); }
        }

        // 2. Staging bytes budget exceeded -> recovers when Content is replaced.
        {
            var host = new NativeHost();
            var handler = new RenderSurfaceHandler(host);
            var graph = new Scene3DGraph(new Render3DSceneBudgets(maximumStagingBytes: 4096));
            var bigTex = new GpuTextureData(64, 64, new byte[64 * 64 * 4]);
            var n = graph.CreateNode("Heavy");
            n.Mesh = Mesh3DContent.CreateCube(texture: bigTex);
            using var renderer = new NativeRender3DRenderer { Content = graph };
            using var viewport = new Viewport3D { Renderer = renderer };
            var failed = 0;
            viewport.RenderFailed += (_, _) => failed++;
            handler.SetVirtualView(viewport);
            try
            {
                host.Mount();
                host.Tick();
                Assert.AreEqual(1, failed);
                StringAssert.Contains(viewport.LastRenderError!.Message, "staging budget");

                // Replace Content with a valid light cube -> auto-retries without RetryRendering().
                renderer.Content = Mesh3DContent.CreateCube();
                host.Tick();
                Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
                Assert.IsNull(viewport.LastRenderError);
            }
            finally { handler.DisconnectHandler(); }
        }

        // 3. Invalid scene data (double-precision scale that underflows to a singular float world matrix) -> recovers when transform is fixed.
        {
            var host = new NativeHost();
            var handler = new RenderSurfaceHandler(host);
            var graph = new Scene3DGraph();
            var n = graph.CreateNode("Singular");
            n.Mesh = Mesh3DContent.CreateCube();
            n.Scale = new Vector3d(1e-25, 1e-25, 1e-25);
            using var renderer = new NativeRender3DRenderer { Content = graph };
            using var viewport = new Viewport3D { Renderer = renderer };
            var failed = 0;
            viewport.RenderFailed += (_, _) => failed++;
            handler.SetVirtualView(viewport);
            try
            {
                host.Mount();
                host.Tick();
                Assert.AreEqual(1, failed);
                Assert.IsInstanceOfType<ArgumentOutOfRangeException>(viewport.LastRenderError);

                // Fix scale -> auto-retries without RetryRendering().
                n.Scale = Vector3d.One;
                host.Tick();
                Assert.AreEqual(1, renderer.Diagnostics.SubmittedFrames);
                Assert.IsNull(viewport.LastRenderError);
            }
            finally { handler.DisconnectHandler(); }
        }
    }

    [TestMethod]
    public void Viewport3DGpuSurfaceRendererWithTriangleSessionRecoversOnSceneChange()
    {
        var host = new FakeGpuHost();
        var handler = new RenderSurfaceHandler(host);
        var graph = new Scene3DGraph();
        var small = AddCubeGroup(graph, "s", 8, Vector3d.Zero);
        using var session = new TriangleSurfaceSession { Content = graph };
        var gpuRenderer = new GpuSurfaceRenderer(session);
        using var viewport = new Viewport3D { Renderer = gpuRenderer };
        var failed = 0;
        viewport.RenderFailed += (_, _) => failed++;
        handler.SetVirtualView(viewport);
        try
        {
            host.Tick();
            Assert.AreEqual(1, host.SceneDraws);

            var big = AddCubeGroup(graph, "b", 1100, Vector3d.Zero);
            viewport.InvalidateVisual();
            host.Tick();
            Assert.AreEqual(1, failed);
            Assert.AreEqual(1, host.SceneDraws);
            Assert.IsNotNull(viewport.LastRenderError);

            // Unchanged -> no retry.
            host.Tick();
            Assert.AreEqual(1, failed);

            // Shrink scene -> auto-recovers without RetryRendering().
            big.IsVisible = false;
            host.Tick();
            Assert.AreEqual(2, host.SceneDraws);
            Assert.IsNull(viewport.LastRenderError);
        }
        finally { handler.DisconnectHandler(); }
    }

    [TestMethod]
    public void Viewport3DDeviceLossDoesNotAutoRetryOnSceneChange()
    {
        var host = new NativeHost();
        var handler = new RenderSurfaceHandler(host);
        var graph = new Scene3DGraph();
        var node = graph.CreateNode("Part");
        node.Mesh = Mesh3DContent.CreateCube();
        using var renderer = new NativeRender3DRenderer { Content = graph };
        using var viewport = new Viewport3D { Renderer = renderer };
        var failed = 0;
        viewport.RenderFailed += (_, _) => failed++;
        handler.SetVirtualView(viewport);
        try
        {
            host.Mount();
            host.SubmitError = new COMException("DXGI_ERROR_DEVICE_REMOVED", unchecked((int)0x887A0005));
            host.Tick();
            Assert.AreEqual(1, failed);
            Assert.IsInstanceOfType<COMException>(viewport.LastRenderError);

            // Mutating scene, camera, content, or InvalidateVisual must NOT clear device loss fault.
            host.SubmitError = null;
            var requestsBefore = host.FrameRequests;
            node.Position = new Vector3d(1, 0, 0);
            renderer.Camera = new Camera3D(new Vector3(0, 2, 6), Vector3.Zero, Vector3.UnitY);
            viewport.InvalidateVisual();
            host.Tick();

            Assert.AreEqual(requestsBefore, host.FrameRequests);
            Assert.AreEqual(0, host.Submits);
            Assert.IsNotNull(viewport.LastRenderError);

            // Explicit RetryRendering() still recovers.
            viewport.RetryRendering();
            host.Tick();
            Assert.AreEqual(1, host.Submits);
            Assert.IsNull(viewport.LastRenderError);
        }
        finally { handler.DisconnectHandler(); }
    }

    /// <summary>Implements ONLY public IRender3DSession (like extension VulkanCompositionSession or third-party sessions).</summary>
    private sealed class PublicOnly3DSession : IRender3DSession
    {
        private IGpuScene3DSurfaceFeature? _gpu;
        private RenderSurfaceInfo? _info;
        private IGpuSurfaceLease? _lease;
        private Camera3D _camera = Camera3D.Default;
        private IRender3DContent? _content;
        public Render3DCapabilities Capabilities { get; } = new("PublicOnly", true, true, true);
        public Render3DFrameDiagnostics Diagnostics { get; } = new();
        public event EventHandler? FrameRequested;

        public Camera3D Camera
        {
            get => _camera;
            set { _camera = value ?? throw new ArgumentNullException(nameof(value)); FrameRequested?.Invoke(this, EventArgs.Empty); }
        }

        public IRender3DContent? Content
        {
            get => _content;
            set
            {
                if (_content is Scene3DGraph oldGraph) oldGraph.Changed -= OnGraphChanged;
                _content = value;
                if (_content is Scene3DGraph newGraph) newGraph.Changed += OnGraphChanged;
                FrameRequested?.Invoke(this, EventArgs.Empty);
            }
        }

        private void OnGraphChanged(object? sender, EventArgs e) => FrameRequested?.Invoke(this, EventArgs.Empty);

        public void Attach(IRenderSurfaceGpuFeature device) => _gpu = (IGpuScene3DSurfaceFeature)device;
        public void Resize(RenderSurfaceInfo info)
        {
            _info = info;
            _lease?.Dispose();
            _lease = _gpu!.CreateGpuSurface(info.PixelWidth, info.PixelHeight);
        }

        public IGpuSurfaceLease? Render(RenderFrame frame)
        {
            Render3DContent.ResolveSceneSubmission(
                _content, _camera, (float)(_info!.LogicalSize.Width / _info.LogicalSize.Height),
                supportsSceneSubmission: true, out var sub, out _, out _, out _);
            if (_lease!.TryBeginWrite(out var w))
            {
                using (w)
                {
                    _gpu!.RenderScene(w!, sub!, transparent: true);
                    w!.Publish();
                }
            }
            Diagnostics.SubmittedFrames++;
            return _lease;
        }

        public void Detach() { _lease?.Dispose(); _lease = null; _gpu = null; _info = null; }
        public void Dispose()
        {
            if (_content is Scene3DGraph g) g.Changed -= OnGraphChanged;
            Detach();
            FrameRequested = null;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Viewport3DPublicOnlySessionRecoversViaFrameRequestedFallback(bool wrapInProducer)
    {
        var host = new FakeGpuHost();
        var handler = new RenderSurfaceHandler(host);
        var graph = new Scene3DGraph();
        var small = AddCubeGroup(graph, "s", 8, Vector3d.Zero);
        using var session = new PublicOnly3DSession { Content = graph };
        IGpuSurfaceProducer producer = wrapInProducer ? new Render3DSurfaceProducer(session) : session;
        var gpuRenderer = new GpuSurfaceRenderer(producer);
        using var viewport = new Viewport3D { Renderer = gpuRenderer };
        var failed = 0;
        viewport.RenderFailed += (_, _) => failed++;
        handler.SetVirtualView(viewport);
        try
        {
            host.Tick();
            Assert.AreEqual(1, host.SceneDraws);
            Assert.IsNull(viewport.LastRenderError);

            // Exceed batch budget.
            var big = AddCubeGroup(graph, "b", 1100, Vector3d.Zero);
            viewport.InvalidateVisual();
            host.Tick();
            Assert.AreEqual(1, failed);
            Assert.AreEqual(1, host.SceneDraws);
            Assert.IsNotNull(viewport.LastRenderError);

            // Unchanged -> no retry.
            var requestsBeforeIdle = host.FrameRequests;
            host.Tick();
            Assert.AreEqual(requestsBeforeIdle, host.FrameRequests);
            Assert.AreEqual(1, failed);

            // Mutate graph (fires ONLY public FrameRequested, NO InvalidateVisual, NO RetryRendering) -> recovers!
            big.IsVisible = false;
            host.Tick();
            Assert.AreEqual(2, host.SceneDraws);
            Assert.IsNull(viewport.LastRenderError);
        }
        finally { handler.DisconnectHandler(); }
    }
}
