using System.Collections.Concurrent;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.IndependentGpu;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class WaylandCompositionWindowTests
{
    private static readonly RenderSurfaceInfo Info = new(new Size(100, 80), 150, 120, 1.5, 1);
    private static readonly WaylandCompositionWindow.Geometry Geometry = new(10, 20, 100, 80, 0, 0, 100, 80);
    [TestMethod]
    public void ParentRoleAndLayoutStayOnUiWhileEglAndEventsStayOnWorker()
    {
        var native = new Native(); var queue = new ConcurrentQueue<Action>(); var ui = Environment.CurrentManagedThreadId; var commits = 0;
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 7, () => commits++);
        var task = Task.Run(() =>
        {
            Assert.AreEqual((nint)9, window.CreateWindow(0, Info)); window.Resize(Info);
            for (var i = 0; i < 100; i++) { window.BeforePresent(); window.AfterPresent(); }
        });
        Dispatch(queue); task.GetAwaiter().GetResult();
        Assert.AreEqual(ui, native.RoleThread); Assert.AreNotEqual(ui, native.EglThread); Assert.AreEqual(native.EglThread, native.EventThread);
        Assert.AreEqual(1, commits); Assert.IsTrue(queue.IsEmpty, "Animation presentation must not post GTK frames.");
        Assert.IsFalse(window.OwnsEglDisplay); Assert.AreEqual(0x31d8u, window.EglPlatform);
        Assert.AreEqual(0, window.SwapInterval);
        Assert.IsTrue(window.SetGeometry(new(30, 40, 100, 80, 0, 0, 100, 80)));
        Assert.AreEqual(ui, native.GeometryThread); Assert.AreEqual(2, commits);
        Assert.IsFalse(window.SetGeometry(new(30, 40, 100, 80, 0, 0, 100, 80))); Assert.AreEqual(2, commits);
        window.CancelOnUiThread(); Assert.AreEqual(ui, native.DetachThread);
    }
    [TestMethod]
    public void CloseBeforeUiPreparationUnblocksWorkerAndDiscardsLateCallback()
    {
        var native = new Native(); var queue = new ConcurrentQueue<Action>();
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 7, () => Assert.Fail());
        var task = Task.Run(() => Assert.ThrowsExactly<ObjectDisposedException>(() => window.CreateWindow(0, Info)));
        Wait(() => !queue.IsEmpty); window.CancelOnUiThread(); Assert.IsTrue(task.Wait(2000));
        window.Dispose(); while (queue.TryDequeue(out var callback)) callback();
        Assert.AreEqual(0, native.RoleThread); Assert.AreEqual(0, native.EglThread); Assert.AreEqual(1, native.Disposals);
    }
    [TestMethod]
    public void ReplacedParentCannotReceiveSubsurfaceRoleAndFailureReleasesNativeLease()
    {
        var native = new Native(); var queue = new ConcurrentQueue<Action>();
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 8, () => Assert.Fail());
        var task = Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => window.CreateWindow(0, Info)));
        Dispatch(queue); task.GetAwaiter().GetResult(); Assert.AreEqual(0, native.RoleThread);
        window.Dispose(); Assert.AreEqual(1, native.Disposals);
    }
    [TestMethod]
    public void FractionalDpiClipRoundsInwardsAndFullyClippedTargetHasZeroScissor()
    {
        using var window = new WaylandCompositionWindow(new Native(), 7, new(0, 0, 100, 80, 3, 5, 70, 60), _ => { }, () => 7, () => { });
        window.GetPixelClip(Info, out var x, out var y, out var width, out var height);
        Assert.AreEqual(5, x); Assert.AreEqual(8, y); Assert.AreEqual(104, width); Assert.AreEqual(89, height);
        window.SetGeometry(new(0, 0, 100, 80, 120, 90, 10, 10)); window.GetPixelClip(Info, out x, out y, out width, out height);
        Assert.AreEqual(150, x); Assert.AreEqual(120, y); Assert.AreEqual(0, width); Assert.AreEqual(0, height);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WaylandCompositionWindow.Geometry(0, 0, 0, 10, 0, 0, 0, 0));
        var error = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new WaylandCompositionWindow.Geometry(0, 0, 10, 0, 0, 0, 0, 0));
        Assert.AreEqual("height", error.ParamName);
    }
    [TestMethod]
    public void NativePreparationFailureDoesNotCommitParentOrCreateEglWindow()
    {
        var native = new Native { FailRole = true }; var queue = new ConcurrentQueue<Action>();
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 7, () => Assert.Fail());
        var task = Task.Run(() => Assert.ThrowsExactly<InvalidOperationException>(() => window.CreateWindow(0, Info)));
        Dispatch(queue); task.GetAwaiter().GetResult(); Assert.AreEqual(0, native.EglThread);
        window.CancelOnUiThread(); window.Dispose(); Assert.AreEqual(1, native.Disposals);
    }
    [TestMethod]
    public void ClippingDuringSwapUnmapsTheRacedFrameWithoutPostingAnotherGtkFrame()
    {
        var native = new Native(); var queue = new ConcurrentQueue<Action>(); var commits = 0;
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 7, () => commits++);
        using var beforeSwap = new ManualResetEventSlim(); using var afterSwap = new ManualResetEventSlim();
        var task = Task.Run(() =>
        {
            window.CreateWindow(0, Info); beforeSwap.Set(); afterSwap.Wait(); window.AfterPresent();
        });
        Dispatch(queue); Assert.IsTrue(beforeSwap.Wait(2000));
        try { window.SetGeometry(new(10, 20, 100, 80, 100, 80, 0, 0)); } finally { afterSwap.Set(); }
        task.GetAwaiter().GetResult(); Assert.AreEqual(1, native.Unmaps); Assert.AreEqual(1, commits); Assert.IsTrue(queue.IsEmpty);
        window.CancelOnUiThread(); window.AfterPresent(); Assert.AreEqual(1, native.Unmaps);
    }
    [TestMethod]
    public void ClosingWhileHdrMetadataWaitsDoesNotWaitForThePrivateQueue()
    {
        using var entered = new ManualResetEventSlim(); using var resume = new ManualResetEventSlim();
        var native = new Native { Preparing = () => { entered.Set(); Assert.IsTrue(resume.Wait(3000)); } };
        var queue = new ConcurrentQueue<Action>();
        using var window = new WaylandCompositionWindow(native, 7, Geometry, queue.Enqueue, () => 7, () => { });
        var task = Task.Run(() => Assert.ThrowsExactly<ObjectDisposedException>(() => window.CreateWindow(0, Info)));
        Dispatch(queue); Assert.IsTrue(entered.Wait(2000));
        try { window.CancelOnUiThread(); Assert.AreEqual(Environment.CurrentManagedThreadId, native.DetachThread); }
        finally { resume.Set(); }
        Assert.IsTrue(task.Wait(2000)); Assert.AreEqual(0, native.EglThread);
    }
    private static void Wait(Func<bool> condition) => Assert.IsTrue(SpinWait.SpinUntil(condition, 3000));
    private static void Dispatch(ConcurrentQueue<Action> queue)
    { Wait(() => !queue.IsEmpty); Assert.IsTrue(queue.TryDequeue(out var action)); action!(); }
    private sealed class Native : IWaylandCompositionNative
    {
        public nint Display => 11;
        public int RoleThread, EglThread, GeometryThread, EventThread, DetachThread, Disposals, Unmaps;
        public bool FailRole;
        public void DiscoverGlobals() { }
        public void CreateSubsurface(nint parent, WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info)
        { RoleThread = Environment.CurrentManagedThreadId; if (FailRole) throw new NotSupportedException("protocol"); }
        public void PrepareEglWindow() { Preparing?.Invoke(); }
        internal Action? Preparing;
        public nint CreateEglWindow(RenderSurfaceInfo info) { EglThread = Environment.CurrentManagedThreadId; return 9; }
        public void SetGeometry(WaylandCompositionWindow.Geometry geometry, RenderSurfaceInfo info) => GeometryThread = Environment.CurrentManagedThreadId;
        public void ResizeEglWindow(RenderSurfaceInfo info) => Assert.AreEqual(EglThread, Environment.CurrentManagedThreadId);
        public void DispatchPending() => EventThread = Environment.CurrentManagedThreadId;
        public void DetachSubsurface() => DetachThread = Environment.CurrentManagedThreadId;
        public void Unmap() => Unmaps++;
        public void Dispose() => Disposals++;
    }
}
