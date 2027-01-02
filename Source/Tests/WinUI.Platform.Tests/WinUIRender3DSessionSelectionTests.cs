using System.Numerics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.Direct3D11;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.Rendering.ThreeD;
using MicroSugar.Mxui.WinUI.Rendering.ThreeD;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace WinUI.Platform.Tests;

[TestClass]
[DoNotParallelize]
public sealed class WinUIRender3DSessionSelectionTests
{
    private static readonly RenderSurfaceInfo Surface64 = new(new Size(64, 64), 64, 64, 1, 1);
    private static readonly RenderFrame Frame1 = new(1, TimeSpan.Zero, TimeSpan.Zero);

    private sealed class TestApp : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    private sealed class TestLifeCycle : IApplicationLifeCycle
    {
        public Task<bool> OnStarting() => Task.FromResult(true);
        public Task<bool> OnStopping() => Task.FromResult(true);
        public Task<bool> OnStopped() => Task.FromResult(true);
        public void RequestShutdown() { }
    }

    private sealed class TestViewHandlerProvider : ViewHandlerProviderBase
    {
        protected override IViewHandler? OnCreateViewHandler(Type type) => null;
    }

    /// <summary>Simulates WinUI:NativeGpu (WinUIHdrDrawingFeature), which exposes a shared Direct3D11Device
    /// and creates Direct3D11Texture leases.</summary>
    private sealed class SharedDirect3D11Feature(Direct3D11Device device) : IRenderSurfaceGpuFeature, IRenderSurfaceGraphicsDeviceFeature
    {
        public GpuBackend GpuBackend => device.GpuBackend;
        public Guid DeviceId => device.DeviceId;
        public IGraphicsDevice GraphicsDevice => device;
        public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) => device.CreateGpuSurface(pixelWidth, pixelHeight);
    }

    /// <summary>Simulates WinUI:Software (Win2DRasterRenderer.RasterSurface), which exposes GpuBackend.Direct3D
    /// without a shared Direct3D11Device or IGpuTriangleSurfaceFeature.</summary>
    private sealed class FakeWin2DDirect3DFeature : IRenderSurfaceGpuFeature
    {
        public GpuBackend GpuBackend => GpuBackend.Direct3D;
        public Guid DeviceId { get; } = Guid.NewGuid();
        public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight)
            => throw new InvalidOperationException("Not called in attach-only selection test.");
    }

    /// <summary>Simulates WinUI:SkiaGpu (WinUISkiaGpuDrawingFeature), which exposes IGpuScene3DSurfaceFeature
    /// over GpuBackend.OpenGL.</summary>
    private sealed class FakeSkiaGpuTriangleFeature : IGpuScene3DSurfaceFeature
    {
        public GpuBackend GpuBackend => GpuBackend.OpenGL;
        public Guid DeviceId { get; } = Guid.NewGuid();
        public string TriangleBackend => "FakeSkiaGpuTriangle";
        public GpuScene3DCapabilities SceneCapabilities => GpuScene3DCapabilities.FullSoftwareCompiled;
        public int SceneDraws { get; private set; }
        public int TriangleDraws { get; private set; }
        public bool CanImport(GpuSurfaceDescriptor descriptor) => descriptor.DeviceId == DeviceId;
        public IGpuSurfaceLease CreateGpuSurface(int pixelWidth, int pixelHeight) =>
            new GpuSurfaceLease<object>(
                new GpuSurfaceDescriptor(GpuBackend, DeviceId, 0, pixelWidth, pixelHeight),
                new object(), _ => { }, () => true, new OrderedGpuQueueSynchronization());
        public void RenderTriangles(GpuSurfaceWriteFrame target, IReadOnlyList<GpuTriangleBatch> batches, Matrix4x4 viewProjection, bool transparent)
            => TriangleDraws++;
        public void RenderScene(GpuSurfaceWriteFrame target, GpuScene3DSubmission submission, bool transparent)
            => SceneDraws++;
    }

    private static IMxuiApplication BuildWinUIApp(RenderDrawingMode mode)
    {
        return ApplicationBuilder.UseMxuiApp<TestApp>()
            .Use(() => new TestLifeCycle())
            .UseViewHandler(() => new TestViewHandlerProvider())
            .UseRender(options =>
            {
                options.NativeGpu = mode is RenderDrawingMode.NativeGpu or RenderDrawingMode.SkiaGpu;
                options.Skia = mode == RenderDrawingMode.SkiaGpu;
                options.Register(new RenderBackendRegistration("WinUI:" + mode, mode,
                    _ => throw new InvalidOperationException("Registration must not allocate native hosts.")));
            })
            .UseRender3D()
            .Build();
    }

    [TestMethod]
    [DataRow(RenderDrawingMode.NativeGpu)]
    [DataRow(RenderDrawingMode.Software)]
    [DataRow(RenderDrawingMode.SkiaGpu)]
    public void UseRender3D_SharedDirect3D11Host_SelectsDirect3D11SessionRegardlessOfAppMode(RenderDrawingMode appMode)
    {
        var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
        try
        {
            var app = BuildWinUIApp(appMode);
            var render3D = Render3DApplication.For(app);

            using var d3d = new Direct3D11Device();
            var sharedFeature = new SharedDirect3D11Feature(d3d);
            var graph = new Scene3DGraph();
            graph.CreateNode("Cube").Mesh = Mesh3DContent.CreateCube();

            using var session = render3D.CreateSession();
            session.Content = graph;
            session.Attach(sharedFeature);
            session.Resize(Surface64);

            var lease = session.Render(Frame1);
            Assert.IsNotNull(lease, "Direct3D11Session must render a valid GPU surface lease on shared D3D11 hosts.");
            Assert.IsTrue(lease.IsValid);
            Assert.AreEqual("D3D11 / shared-device texture", session.Capabilities.Backend);
            Assert.AreEqual(1L, session.Diagnostics.SubmittedFrames);
            Assert.IsTrue(lease.TryAcquireRead(out var read));
            using (read)
                Assert.IsNotNull(read!.GetResource<Direct3D11Texture>());

            // CreateView() must also adapt when attached to a shared D3D11 host.
            using var view = render3D.CreateView();
            Assert.IsInstanceOfType<IRender3DSession>(view);
            var viewSession = (IRender3DSession)view;
            viewSession.Content = graph;
            viewSession.Attach(sharedFeature);
            viewSession.Resize(Surface64);
            var viewLease = viewSession.Render(Frame1);
            Assert.IsNotNull(viewLease);
            Assert.IsTrue(viewLease.IsValid);
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod]
    [DataRow(RenderDrawingMode.Software)]
    [DataRow(RenderDrawingMode.NativeGpu)]
    [DataRow(RenderDrawingMode.SkiaGpu)]
    public void UseRender3D_Win2DDirect3DHost_SelectsWinUIDirect3D11SessionRegardlessOfAppMode(RenderDrawingMode appMode)
    {
        var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
        try
        {
            var app = BuildWinUIApp(appMode);
            var render3D = Render3DApplication.For(app);

            using var session = render3D.CreateSession();
            session.Attach(new FakeWin2DDirect3DFeature());
            Assert.AreEqual("WinUI / same-device Direct3D11 depth cube", session.Capabilities.Backend);
            session.Detach();
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod]
    [DataRow(RenderDrawingMode.SkiaGpu)]
    [DataRow(RenderDrawingMode.Software)]
    [DataRow(RenderDrawingMode.NativeGpu)]
    public void UseRender3D_SkiaGpuTriangleHost_SelectsTriangleSurfaceSessionRegardlessOfAppMode(RenderDrawingMode appMode)
    {
        var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
        try
        {
            var app = BuildWinUIApp(appMode);
            var render3D = Render3DApplication.For(app);

            var skiaFeature = new FakeSkiaGpuTriangleFeature();
            var graph = new Scene3DGraph();
            graph.CreateNode("Cube").Mesh = Mesh3DContent.CreateCube();

            using var session = render3D.CreateSession();
            session.Content = graph;
            session.Attach(skiaFeature);
            session.Resize(Surface64);

            var lease = session.Render(Frame1);
            Assert.IsNotNull(lease);
            Assert.IsTrue(lease.IsValid);
            Assert.AreEqual("FakeSkiaGpuTriangle", session.Capabilities.Backend);
            Assert.AreEqual(1, skiaFeature.SceneDraws);
            Assert.AreEqual(1L, session.Diagnostics.SubmittedFrames);
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod]
    public void UseRender3D_DeviceLossAndRebuild_PreservesStateAndReselectsMatchingSession()
    {
        var previous = MxuiApplication.IsInitialized ? MxuiApplication.SharedApplication : null;
        try
        {
            var app = BuildWinUIApp(RenderDrawingMode.NativeGpu);
            var render3D = Render3DApplication.For(app);

            var customCamera = new Camera3D(new Vector3(0, 2, 5), Vector3.Zero, Vector3.UnitY);
            var graph = new Scene3DGraph();
            var node = graph.CreateNode("Part");
            node.Mesh = Mesh3DContent.CreateCube();

            using var session = render3D.CreateSession();
            var frameRequests = 0;
            session.FrameRequested += (_, _) => frameRequests++;
            session.Camera = customCamera;
            session.Content = graph;

            // First D3D11 device attaches and renders.
            using (var d3d1 = new Direct3D11Device())
            {
                session.Attach(new SharedDirect3D11Feature(d3d1));
                session.Resize(Surface64);
                var lease1 = session.Render(Frame1);
                Assert.IsNotNull(lease1);
                Assert.AreEqual("D3D11 / shared-device texture", session.Capabilities.Backend);

                // Device loss classification must remain active.
                Assert.IsInstanceOfType<IRender3DDeviceFailureSource>(session);
                var failureSource = (IRender3DDeviceFailureSource)session;
                Assert.IsTrue(failureSource.IsDeviceLost(new COMException("DXGI_ERROR_DEVICE_REMOVED", unchecked((int)0x887A0005))));
                Assert.IsFalse(failureSource.IsDeviceLost(new InvalidOperationException("Scene render batch budget exceeded (1024).")));

                session.Detach();
            }

            // Rebuild on a new D3D11 device preserves Camera, Content, and graph invalidation.
            using (var d3d2 = new Direct3D11Device())
            {
                session.Attach(new SharedDirect3D11Feature(d3d2));
                session.Resize(new RenderSurfaceInfo(new Size(64, 64), 64, 64, 1, 2));
                var lease2 = session.Render(new RenderFrame(2, TimeSpan.FromMilliseconds(16), TimeSpan.FromMilliseconds(16)));
                Assert.IsNotNull(lease2);
                Assert.IsTrue(lease2.IsValid);
                Assert.AreEqual("D3D11 / shared-device texture", session.Capabilities.Backend);
                Assert.AreSame(customCamera, session.Camera);
                Assert.AreSame(graph, session.Content);

                var beforeMutate = frameRequests;
                node.Position = new Vector3d(0.5, 0, 0);
                Assert.IsGreaterThan(beforeMutate, frameRequests, "Scene3DGraph.Changed must still raise FrameRequested after rebuild.");
                session.Detach();
            }

            // Re-attaching after Detach to a different host GPU feature (e.g. SkiaGpu triangle host) re-selects cleanly.
            var skiaFeature = new FakeSkiaGpuTriangleFeature();
            session.Attach(skiaFeature);
            session.Resize(new RenderSurfaceInfo(new Size(64, 64), 64, 64, 1, 3));
            var lease3 = session.Render(new RenderFrame(3, TimeSpan.FromMilliseconds(32), TimeSpan.FromMilliseconds(16)));
            Assert.IsNotNull(lease3);
            Assert.AreEqual("FakeSkiaGpuTriangle", session.Capabilities.Backend);
            Assert.AreEqual(1, skiaFeature.SceneDraws);
            Assert.AreSame(customCamera, session.Camera);
            Assert.AreSame(graph, session.Content);
        }
        finally
        {
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }
}
