using MicroSugar.Mxui.iOS;
using UIKit;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class SceneConnectionTests
{
    private sealed class Host<T>(Func<Task<bool>> start) : MxuiWindowSceneDelegate
    {
        public int Starts { get; private set; }
        protected override Task<bool> StartApplicationAsync() { Starts++; return start(); }
        public void Connect(UIScene scene) => WillConnect(scene, new(), new());
    }

    [TestCleanup]
    public void Reset() => IOSContext.MainWindow = null;

    [TestMethod]
    public void ReconnectReusesStartupAndIgnoresOldDisconnect()
    {
        var host = new Host<int>(() => Task.FromResult(true));
        var window = IOSContext.MainWindow = new();
        var old = new UIWindowScene();
        var next = new UIWindowScene();
        host.Connect(new UIScene());
        Assert.AreEqual(0, host.Starts);
        host.Connect(old);
        host.Connect(old);
        Assert.AreEqual(1, window.Presentations);
        host.Connect(next);
        host.DidDisconnect(old);
        Assert.AreSame(next, window.WindowScene);
        Assert.AreSame(window, host.Window);
        Assert.AreEqual(1, host.Starts);
        host.DidDisconnect(next);
        Assert.IsNull(host.Window);
        Assert.AreSame(window, IOSContext.MainWindow);
    }

    [TestMethod]
    public async Task ReentrantTakeoverInvalidatesPendingConnection()
    {
        var ready = new TaskCompletionSource<bool>();
        var window = IOSContext.MainWindow = new();
        var next = new UIWindowScene();
        var replacement = new Host<long>(() => throw new InvalidOperationException());
        var first = new Host<long>(() => { replacement.Connect(next); return ready.Task; });
        first.Connect(new UIWindowScene());
        ready.SetResult(true);
        for (var i = 0; i < 100 && replacement.Window is null; i++) await Task.Delay(10);
        Assert.AreEqual(0, replacement.Starts);
        Assert.IsNull(first.Window);
        Assert.AreSame(next, window.WindowScene);
        Assert.AreEqual(1, window.Presentations);
    }

    [TestMethod]
    public void DisconnectDuringStartAndFailedStartsDoNotAttach()
    {
        var scene = new UIWindowScene();
        var window = IOSContext.MainWindow = new();
        Host<byte> host = null!;
        host = new(() => { host.DidDisconnect(scene); return Task.FromResult(true); });
        host.Connect(scene);
        Assert.IsNull(host.Window);
        var failed = new Host<bool>(() => Task.FromResult(false));
        failed.Connect(scene);
        failed.Connect(scene);
        Assert.AreEqual(1, failed.Starts);
        Assert.AreEqual(0, window.Presentations);
        IOSContext.MainWindow = null;
        var empty = new Host<short>(() => Task.FromResult(true));
        empty.Connect(scene);
        Assert.IsNull(empty.Window);
    }

    private sealed class PostedExceptionContext : SynchronizationContext
    {
        public Queue<Action> Callbacks { get; } = new();
        public int Pending { get; private set; }
        public override void OperationStarted() => Pending++;
        public override void OperationCompleted() => Pending--;
        public override void Post(SendOrPostCallback callback, object? state)
            => Callbacks.Enqueue(() => callback(state));
    }

    [TestMethod]
    public void StartupFaultIsRethrownOnceAfterRecordingFailure()
    {
        var scene = new UIWindowScene();
        var window = IOSContext.MainWindow = new();
        var error = new InvalidOperationException("expected");
        var context = new PostedExceptionContext();
        var original = SynchronizationContext.Current;
        var host = new Host<string>(() => throw error);
        try
        {
            SynchronizationContext.SetSynchronizationContext(context);
            host.Connect(scene);
            // A cached false completes synchronously. A pending task keeps the async void operation open.
            host.Connect(scene);
            Assert.AreEqual(1, host.Starts);
            Assert.AreEqual(0, context.Pending);
            Assert.AreEqual(1, context.Callbacks.Count);
            var posted = context.Callbacks.Dequeue();
            Assert.AreSame(error, Assert.ThrowsExactly<InvalidOperationException>(posted));
            Assert.IsNull(host.Window);
            Assert.AreEqual(0, window.Presentations);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(original);
        }
    }
}
