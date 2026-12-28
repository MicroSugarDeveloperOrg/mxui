using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.Rendering.IndependentGpu;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class HarmonyOSIndependentCompositionTests
{
    public class Backend : DispatchProxy
    {
        private int _next = 100;
        public List<nint> Decorative { get; } = [];
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name == nameof(IOhosArkUINodeBackend.CreateNode)) return (nint)_next++;
            if (method.Name == nameof(IOhosArkUINodeBackend.SetDecorative)) Decorative.Add((nint)args![0]!);
            return method.ReturnType == typeof(bool) ? false : null;
        }
    }

    private sealed class Buffer : IOhosWindowBuffer, IDisposable
    {
        public uint Sequence => 1;
        public void Configure(nint window, int width, int height) { }
        public nint Acquire(nint window, int width, int height) => 1;
        public void Release(bool submit, Rect? pixelRepair = null) { }
        public void Dispose() { }
    }

    private sealed class Presenter(nint window, Exception? failure) : IGpuCompositionPresenter
    {
        internal readonly nint Window = window;
        internal readonly ManualResetEventSlim MayClose = new(true);
        internal volatile bool Disposed;
        internal RenderSurfaceInfo? Info;
        public void Initialize(RenderSurfaceInfo info) { Info = info; if (failure is not null) throw failure; }
        public void Resize(RenderSurfaceInfo info) { }
        public void Upload(int id, int width, int height, byte[] pixels) { }
        public void Remove(int id) { }
        public void Present(GpuCompositionLayerFrame[] layers, int count, RenderSurfaceInfo info) { }
        public void Dispose() { MayClose.Wait(); Disposed = true; }
    }

    private readonly ConcurrentQueue<Action> _posted = new();
    private readonly ConcurrentQueue<Presenter> _presenters = new();
    private Backend _backend = null!;
    private Exception? _failure;
    private int _changes;

    [TestInitialize]
    public void Start()
    {
        HarmonyOSContext.ResetForTests();
        var proxy = DispatchProxy.Create<IOhosArkUINodeBackend, Backend>();
        _backend = (Backend)(object)proxy;
        HarmonyOSArkUI.Backend = proxy;
    }

    [TestCleanup]
    public void Stop()
    {
        HarmonyOSArkUI.Backend = null;
        HarmonyOSContext.ResetForTests();
    }

    private OhosRenderSurfaceHost Create(bool enabled = true)
    {
        var host = new OhosRenderSurfaceHost(0, _ => new Buffer(), _ => { }, () => { }, createArkUINode: true)
            .EnableSoftware(new Buffer(), enabled);
        host.PostIndependent = _posted.Enqueue;
        host.CreateIndependentPresenter = window =>
        {
            var presenter = new Presenter(window, _failure);
            _presenters.Enqueue(presenter);
            return presenter;
        };
        host.SetFrame(new Rect(0, 0, 400, 300));
        host.OnSurfaceCreated(42, 800, 600, 2);
        host.StateChanged += (_, _) => _changes++;
        return host;
    }

    private void Wait(Func<bool> condition)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            if (clock.ElapsedMilliseconds > 5000) Assert.Fail("Timed out.");
            while (_posted.TryDequeue(out var action)) action();
            Thread.Sleep(1);
        }
        while (_posted.TryDequeue(out var action)) action();
    }

    private static T? Get<T>(OhosRenderSurfaceHost host) where T : class, IRenderSurfaceFeature => host.GetFeature<T>();

    [TestMethod]
    public void StaysOffUnlessTheApplicationAsksForIt()
    {
        using var host = Create(enabled: false);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Assert.IsNull(Get<IRenderSurfaceIndependentScrollFeature>(host));
        Assert.IsNull(host.IndependentLayer);
        Assert.AreEqual(1, host.ArkUINode!.Parent!.Children.Count);
        Assert.AreEqual((byte)0, host.ArkUINode!.BackgroundColor!.Value.A, "An empty scene shows the window, not black (C2).");
        Assert.IsNotNull(Get<IRenderSurfaceCompositionFeature>(host));
    }

    [TestMethod]
    public void LayerSitsAboveTheSurfaceTakesNoInputAndServesOnceItsWindowIsReady()
    {
        using var host = Create();
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host), "The system creates the window later.");
        var root = host.ArkUINode!.Parent!;
        var layer = root.Children[1];
        Assert.AreEqual((2, OhosArkUINodeType.XComponent, true), (root.Children.Count, layer.NodeType, layer.IsDecorative));
        CollectionAssert.AreEqual(new[] { layer.NativeHandle }, _backend.Decorative);
        Assert.AreEqual((byte)0, layer.BackgroundColor!.Value.A);
        Assert.AreEqual((root.WidthPx, root.HeightPx), (layer.WidthPx, layer.HeightPx));

        host.IndependentLayer!.SetWindow(7);
        Assert.AreEqual(1, _changes);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host), "The GPU thread is still starting.");
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
        Assert.IsTrue(_changes >= 2);
        var feature = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        Assert.AreSame<object>(feature, Get<IRenderSurfaceIndependentScrollFeature>(host));
        Assert.AreSame<object>(feature, Get<IRenderSurfaceIndependentSpringFeature>(host));
        Assert.AreSame<object>(feature, Get<IRenderSurfaceIndependentCompositionTreeFeature>(host));
        var capabilities = ((IIndependentCompositionCapabilitiesProvider)feature!).IndependentCapabilities;
        Assert.AreEqual(IndependentCompositionExecution.DedicatedGpuThread, capabilities.Execution);
        Assert.IsTrue(capabilities.AnimationFeatures.HasFlag(IndependentCompositionAnimationFeatures.KeyFrames));
        Assert.AreEqual((1, (nint)7, 800), (_presenters.Count, _presenters.Single().Window, _presenters.Single().Info!.PixelWidth));
        Assert.IsNotNull(Get<IRenderSurfaceInputFeature>(host), "Other features keep their owner.");

        host.SetFrame(new Rect(0, 0, 500, 300));
        Assert.AreEqual(root.WidthPx, layer.WidthPx);
    }

    [TestMethod]
    public void ResizeHideAndWindowLossReplaceThePresenterOneAtATime()
    {
        using var host = Create();
        _ = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        host.IndependentLayer!.SetWindow(7);
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
        var first = _presenters.Single();
        first.MayClose.Reset();
        host.OnSurfaceChanged(900, 600, 2);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Assert.AreEqual(1, _presenters.Count, "The window still belongs to the first EGL surface.");
        first.MayClose.Set();
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
        Assert.IsTrue(first.Disposed);
        Assert.AreEqual((2, 900), (_presenters.Count, _presenters.Last().Info!.PixelWidth));

        host.SetVisible(false);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Wait(() => _presenters.Last().Disposed);
        host.SetVisible(true);
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
        host.IndependentLayer.SetWindow(0);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        host.IndependentLayer.SetWindow(8);
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
        Assert.AreEqual((4, (nint)8), (_presenters.Count, _presenters.Last().Window));

        var root = host.ArkUINode!.Parent!;
        var node = root.Children[1];
        host.Dispose();
        Assert.IsTrue(node.IsDisposed);
        Wait(() => _presenters.All(presenter => presenter.Disposed));
    }

    [TestMethod]
    public void TheFirstAnimationWaitsForTheLayerInsteadOfBeingRefused()
    {
        using var host = Create();
        Assert.IsFalse(host.IsIndependentPending, "Nothing has asked for the layer.");
        // A waiting scene asks again whenever the surface reports a change, and only then.
        IRenderSurfaceIndependentCompositionFeature? received = null;
        host.StateChanged += (_, _) => received ??= Get<IRenderSurfaceIndependentCompositionFeature>(host);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Assert.IsTrue(host.IsIndependentPending);
        host.IndependentLayer!.SetWindow(7);
        Assert.IsTrue(received is not null || host.IsIndependentPending);
        Wait(() => received is not null);
        Assert.IsFalse(host.IsIndependentPending);

        host.OnSurfaceChanged(900, 600, 2);
        Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Assert.IsTrue(host.IsIndependentPending, "The layer starts again at the new size.");
        host.Dispose();
        Assert.IsFalse(host.IsIndependentPending);
    }

    /// <summary>libGLESv2 of HarmonyOS does not see the current context when it is opened on its own.</summary>
    [TestMethod]
    public void TheLayerDrawsWithGles3()
    {
        // The constructor would take a reference to a system window.
        var lease = (OhosCompositionLayer.Lease)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(OhosCompositionLayer.Lease));
        GC.SuppressFinalize(lease);
        Assert.AreEqual("libGLESv3.so", lease.GlesLibrary);
        Assert.IsNotNull(typeof(OhosCompositionLayer.Lease).GetInterface("IEglLibraryCompositionWindow"), "The presenter finds the name there.");
    }

    [TestMethod]
    public void NothingWaitsWithoutTheOptionOrAfterTheDeviceFailed()
    {
        using (var off = Create(enabled: false))
        {
            Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(off));
            Assert.IsFalse(off.IsIndependentPending);
        }
        _failure = new NotSupportedException("no GPU");
        using var host = Create();
        _ = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        host.IndependentLayer!.SetWindow(7);
        _ = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        Wait(() => Get<IRenderSurfaceIndependentCompositionDiagnosticsFeature>(host)?.RenderError is not null);
        Assert.IsFalse(host.IsIndependentPending);
    }

    [TestMethod]
    public void FailedDeviceFallsBackUntilTheWindowOrSurfaceChanges()
    {
        _failure = new NotSupportedException("no GPU");
        using var host = Create();
        _ = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        host.IndependentLayer!.SetWindow(7);
        _ = Get<IRenderSurfaceIndependentCompositionFeature>(host);
        Wait(() => Get<IRenderSurfaceIndependentCompositionDiagnosticsFeature>(host)?.RenderError is not null);
        for (int i = 0; i < 5; i++) Assert.IsNull(Get<IRenderSurfaceIndependentCompositionFeature>(host));
        Assert.AreEqual(1, _presenters.Count, "A failed device is not retried for every query.");
        Assert.AreSame(_failure, Get<IRenderSurfaceIndependentCompositionDiagnosticsFeature>(host)!.RenderError);
        Assert.IsNotNull(Get<IRenderSurfaceCompositionFeature>(host));

        _failure = null;
        host.IndependentLayer.SetWindow(8);
        Wait(() => Get<IRenderSurfaceIndependentCompositionFeature>(host) is not null);
    }
}
