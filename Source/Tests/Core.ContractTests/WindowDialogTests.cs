using System.Collections.Concurrent;
using System.Threading;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Dialogs without a platform: which windows are blocked, in which order things end, and nested waits.</summary>
[TestClass]
[DoNotParallelize]
public class WindowDialogTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    /// <summary>Behaves like a desktop platform: closing asks, hides, destroys and reports.</summary>
    private sealed class NativeWindow : IViewHandler
    {
        internal NativeWindow(string name, List<string> log, bool supportsDialogs = true)
        {
            Name = name; _log = log; _supportsDialogs = supportsDialogs;
            Window = new Window(); VirtualView = Window; Window.Handler = this;
        }
        private readonly List<string> _log;
        private readonly bool _supportsDialogs;
        internal string Name { get; }
        internal Window Window { get; }
        internal IWindow? BlockedBy { get; private set; }
        internal bool FailToBlock { get; set; }
        internal bool FailToShow { get; set; }
        public IVirtualView? VirtualView { get; private set; }
        public IPlatformView? PlatformView => null;
        public void SetVirtualView(IVirtualView view) => VirtualView = view;
        public void UpdateValue(string property) { }
        public void DisconnectHandler() { }
        public bool Invoke(string command, object? args = null)
        {
            switch (command)
            {
                case WindowInputBlockRequest.Command:
                    if (!_supportsDialogs) return false;
                    var blocker = ((WindowInputBlockRequest)args!).BlockedBy;
                    if (blocker is null && BlockedBy is null) return true;
                    if (blocker is not null && FailToBlock) throw new InvalidOperationException("block " + Name);
                    BlockedBy = blocker;
                    _log.Add(blocker is null ? $"free {Name}" : $"block {Name}");
                    return true;
                case nameof(IWindow.Show):
                    if (FailToShow) throw new InvalidOperationException("show " + Name);
                    _log.Add($"show {Name}");
                    Window.OnShown(EventArgs.Empty); Window.OnActivated(EventArgs.Empty);
                    return true;
                case nameof(IWindow.Activate):
                    _log.Add($"activate {Name}"); Window.OnActivated(EventArgs.Empty);
                    return true;
                case nameof(IWindow.Hide):
                    Window.OnHidden(EventArgs.Empty);
                    return true;
                case nameof(IWindow.Close):
                    var closing = new WindowClosingEventArgs(isCancelable: true);
                    Window.OnClosing(closing);
                    if (closing.Cancel) return true;
                    _log.Add($"destroy {Name}");
                    Window.OnHidden(EventArgs.Empty);
                    Window.OnClosed(EventArgs.Empty);
                    return true;
            }
            return false;
        }
    }

    private readonly List<string> _log = new();
    private MxuiApplication? _previous;
    private App _app = default!;
    private WindowManager _windows = default!;

    [TestInitialize]
    public void Setup()
    {
        _previous = TestAppContext.EnsureInitialized();
        _app = new App();
        _app.ViewHandlerService.AppendViewHandlerProvider(_previous.ViewHandlerProvider);
        MxuiApplication.SharedApplication = _app;
        _windows = (WindowManager)_app.Windows;
        _windows.ExitMode = AppExitMode.Never;
    }

    [TestCleanup]
    public void Cleanup() { _windows.CloseAll(force: true); MxuiApplication.SharedApplication = _previous!; }

    private NativeWindow Open(string name) { var window = new NativeWindow(name, _log); window.Window.Show(); return window; }
    private NativeWindow Create(string name) => new(name, _log);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ClosedWithoutHiddenClearsVisibilityBeforeNotifyingObservers(bool modal)
    {
        var owner = Open("owner");
        var window = Create("child").Window;
        var result = modal ? window.ShowDialogAsync(owner.Window) : null;
        if (!modal) window.Show();
        Assert.IsTrue(window.IsVisible);
        bool? visibleInClosed = null;
        int hidden = 0;
        window.Closed += (_, _) => visibleInClosed = window.IsVisible;
        window.Hidden += (_, _) => hidden++;

        // WinUI can deliver Closed directly, without a preceding Hidden.
        window.OnClosed(EventArgs.Empty);
        if (result != null) await result;
        Assert.AreEqual(false, visibleInClosed);
        Assert.IsFalse(window.IsVisible);
        Assert.AreEqual(0, hidden, "Do not synthesize a platform Hidden notification.");
    }

    [TestMethod]
    public async Task DialogBlocksEveryOpenWindowAndReturnsItsResult()
    {
        var main = Open("main"); var other = Open("other"); var dialog = Create("dialog");
        _log.Clear();
        var result = dialog.Window.ShowDialogAsync<string>(main.Window);
        Assert.IsTrue(dialog.Window.IsDialog); Assert.AreSame(main.Window, dialog.Window.Owner);
        Assert.AreSame(dialog.Window, main.BlockedBy); Assert.AreSame(dialog.Window, other.BlockedBy); Assert.IsNull(dialog.BlockedBy);
        CollectionAssert.AreEqual(new[] { "block main", "block other", "show dialog" }, _log, "Windows are blocked before the dialog appears.");
        Assert.IsFalse(result.IsCompleted);
        _log.Clear();
        dialog.Window.Close("saved");
        Assert.AreEqual("saved", await result);
        Assert.IsFalse(dialog.Window.IsDialog);
        CollectionAssert.AreEqual(new[] { "free main", "free other", "activate main", "destroy dialog" }, _log, "Owners accept input before the dialog is destroyed.");
    }

    [TestMethod]
    public async Task OwnerModalityLeavesUnrelatedWindowsUsable()
    {
        var root = Open("root"); var tool = Create("tool"); tool.Window.Owner = root.Window; tool.Window.Show();
        var other = Open("other"); var dialog = Create("dialog");
        var closed = dialog.Window.ShowDialogAsync(tool.Window, WindowModality.Owner);
        Assert.IsNotNull(tool.BlockedBy); Assert.IsNotNull(root.BlockedBy, "The owner's owner is blocked too."); Assert.IsNull(other.BlockedBy);
        dialog.Window.Close(); await closed;
        Assert.IsNull(tool.BlockedBy); Assert.IsNull(root.BlockedBy);
    }

    [TestMethod]
    public async Task ClosingAnInnerDialogReturnsToTheOuterOne()
    {
        var main = Open("main"); var outer = Create("outer"); var inner = Create("inner");
        var outerClosed = outer.Window.ShowDialogAsync(main.Window);
        var innerClosed = inner.Window.ShowDialogAsync();
        Assert.AreSame(outer.Window, inner.Window.Owner, "Without an owner the active window is used.");
        Assert.AreSame(inner.Window, main.BlockedBy, "Clicking the main window must activate the innermost dialog."); Assert.AreSame(inner.Window, outer.BlockedBy);
        inner.Window.Close(); await innerClosed;
        Assert.IsNull(outer.BlockedBy); Assert.AreSame(outer.Window, main.BlockedBy); Assert.IsFalse(outerClosed.IsCompleted);
        outer.Window.Close(); await outerClosed;
        Assert.IsNull(main.BlockedBy);
    }

    [TestMethod]
    public async Task ADialogThatIsNotActiveDoesNotTakeTheFocusBack()
    {
        var main = Open("main"); var dialog = Create("dialog");
        var closed = dialog.Window.ShowDialogAsync(main.Window);
        dialog.Window.OnDeactivated(EventArgs.Empty); // the user switched to another application
        _log.Clear(); dialog.Window.Close(); await closed;
        CollectionAssert.DoesNotContain(_log, "activate main");
    }

    [TestMethod]
    public async Task AWindowOpenedFromADialogStaysUsable()
    {
        var main = Open("main"); var dialog = Create("dialog");
        var closed = dialog.Window.ShowDialogAsync(main.Window);
        var later = Open("later");
        Assert.IsNull(later.BlockedBy, "Only windows that were open when the dialog appeared are blocked, as in WPF.");
        dialog.Window.Close(); await closed;
    }

    [TestMethod]
    public async Task ACancelledCloseKeepsTheDialogAndDropsTheResult()
    {
        var main = Open("main"); var dialog = Create("dialog"); var cancel = true;
        dialog.Window.Closing += (_, e) => e.Cancel = cancel;
        var result = dialog.Window.ShowDialogAsync<string>(main.Window);
        dialog.Window.Close("early");
        Assert.IsFalse(result.IsCompleted); Assert.IsTrue(dialog.Window.IsDialog); Assert.IsNotNull(main.BlockedBy);
        cancel = false; dialog.Window.Close();
        Assert.IsNull(await result);
    }

    [TestMethod]
    public async Task ClosingTheOwnerFromCodeEndsItsDialogsFirst()
    {
        var main = Open("main"); var outer = Create("outer"); var inner = Create("inner"); var asked = 0;
        inner.Window.Closing += (_, _) => asked++;
        var outerClosed = outer.Window.ShowDialogAsync(main.Window); var innerClosed = inner.Window.ShowDialogAsync(outer.Window);
        _log.Clear();
        main.Window.Close();
        await outerClosed; await innerClosed;
        CollectionAssert.AreEqual(new[] { "destroy inner", "destroy outer", "destroy main" }, _log.Where(entry => entry.StartsWith("destroy")).ToArray());
        Assert.AreEqual(1, asked, "Each dialog is asked once.");
    }

    [TestMethod]
    public void ADialogCanRefuseToCloseWithItsOwner()
    {
        var main = Open("main"); var dialog = Create("dialog"); dialog.Window.Closing += (_, e) => e.Cancel = e.IsCancelable;
        var closed = dialog.Window.ShowDialogAsync(main.Window);
        main.Window.Close();
        Assert.IsTrue(main.Window.IsVisible); Assert.IsFalse(closed.IsCompleted); Assert.IsNotNull(main.BlockedBy);
    }

    [TestMethod]
    public async Task HidingEndsTheDialogAndItCanBeShownAgain()
    {
        var main = Open("main"); var dialog = Create("dialog");
        var first = dialog.Window.ShowDialogAsync(main.Window);
        dialog.Window.Hide(); await first;
        Assert.IsNull(main.BlockedBy); Assert.AreSame(main.Window, _windows.Active);
        var second = dialog.Window.ShowDialogAsync(main.Window);
        Assert.IsNotNull(main.BlockedBy); dialog.Window.Close(); await second;
    }

    [TestMethod]
    public async Task ApplicationExitFinishesOpenDialogs()
    {
        var main = Open("main"); var dialog = Create("dialog");
        var closed = dialog.Window.ShowDialogAsync<int>(main.Window);
        _windows.Modal.EndAll();
        Assert.AreEqual(0, await closed); Assert.IsFalse(dialog.Window.IsDialog); Assert.IsNull(main.BlockedBy);
    }

    [TestMethod]
    public void AFailedStartLeavesNothingBlocked()
    {
        var main = Open("main"); var other = Open("other"); var dialog = Create("dialog");
        dialog.FailToShow = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => { _ = dialog.Window.ShowDialogAsync(main.Window); });
        Assert.IsNull(main.BlockedBy); Assert.IsFalse(dialog.Window.IsDialog);
        dialog.FailToShow = false; main.FailToBlock = true;
        Assert.ThrowsExactly<InvalidOperationException>(() => { _ = dialog.Window.ShowDialogAsync(main.Window); });
        Assert.IsNull(other.BlockedBy); Assert.IsFalse(dialog.Window.IsVisible);
    }

    [TestMethod]
    public void InvalidRequestsAreRejected()
    {
        var main = Open("main"); var dialog = Create("dialog"); var child = Create("child"); child.Window.Owner = dialog.Window;
        Assert.ThrowsExactly<InvalidOperationException>(() => { _ = main.Window.ShowDialogAsync(); }, "already visible");
        Assert.ThrowsExactly<ArgumentException>(() => { _ = dialog.Window.ShowDialogAsync(dialog.Window); });
        Assert.ThrowsExactly<ArgumentException>(() => { _ = dialog.Window.ShowDialogAsync(child.Window); }, "the owner belongs to the dialog");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => { _ = dialog.Window.ShowDialogAsync(main.Window, (WindowModality)7); });
        var phone = new NativeWindow("phone", _log, supportsDialogs: false);
        Assert.ThrowsExactly<NotSupportedException>(() => { _ = phone.Window.ShowDialogAsync(main.Window); });
        _windows.MultiWindowSupported = false;
        try { Assert.ThrowsExactly<NotSupportedException>(() => { _ = dialog.Window.ShowDialogAsync(main.Window); }); }
        finally { _windows.MultiWindowSupported = true; }
        Assert.IsNull(main.BlockedBy);
    }

    [TestMethod]
    public async Task AResultOfAnotherTypeIsReportedToTheCaller()
    {
        var main = Open("main"); var dialog = Create("dialog");
        var result = dialog.Window.ShowDialogAsync<int>(main.Window);
        dialog.Window.Close("text");
        await Assert.ThrowsExactlyAsync<InvalidCastException>(() => result);
    }

    // —— nested waits ——

    private sealed class LoopDispatcher(bool nested = true) : MxuiDispatcherBase
    {
        private readonly int _thread = Environment.CurrentManagedThreadId;
        private readonly BlockingCollection<Action> _queue = new();
        public override bool IsInvokeRequired => Environment.CurrentManagedThreadId != _thread;
        protected override void Post(Action action) => _queue.Add(action);
        protected internal override bool CanPushFrame => nested;
        protected override void RunFrame(DispatcherFrame frame) { while (frame.Continue) _queue.Take()(); }
        internal void RunQueued() { while (_queue.TryTake(out var action)) action(); }
    }

    [TestMethod]
    [Timeout(30000)]
    public void PostNeverRunsBeforeReturning()
    {
        var dispatcher = new LoopDispatcher(); var ran = false;
        ((IMxuiDispatcher)dispatcher).Post(() => ran = true);
        Assert.IsFalse(ran); dispatcher.RunQueued(); Assert.IsTrue(ran);
    }

    [TestMethod]
    [Timeout(30000)]
    public void AFrameProcessesWorkUntilItEndsAndCanBeEndedFromAnyThread()
    {
        IMxuiDispatcher dispatcher = new LoopDispatcher(); var order = new List<string>(); var frame = new DispatcherFrame();
        Assert.IsTrue(dispatcher.SupportsNestedFrames()); Assert.IsTrue(Task.Run(() => dispatcher.SupportsNestedFrames()).GetAwaiter().GetResult());
        dispatcher.Post(() =>
        {
            var inner = new DispatcherFrame();
            dispatcher.Post(() => { order.Add("inner"); inner.Continue = false; });
            dispatcher.PushFrame(inner); order.Add("after inner");
            new Thread(() => { Thread.Sleep(30); frame.Continue = false; }).Start();
        });
        dispatcher.PushFrame(frame);
        CollectionAssert.AreEqual(new[] { "inner", "after inner" }, order);
        dispatcher.PushFrame(frame); // an ended frame returns at once
    }

    [TestMethod]
    [Timeout(30000)]
    public void FramesAreRejectedWhereTheyCannotWork()
    {
        IMxuiDispatcher phone = new LoopDispatcher(nested: false);
        Assert.IsFalse(phone.SupportsNestedFrames());
        Assert.ThrowsExactly<NotSupportedException>(() => phone.PushFrame(new DispatcherFrame()));
        IMxuiDispatcher desktop = new LoopDispatcher();
        using (DispatcherProcessing.Disable()) Assert.ThrowsExactly<InvalidOperationException>(() => desktop.PushFrame(new DispatcherFrame()), "while drawing");
        Exception? error = null;
        var thread = new Thread(() => { try { desktop.PushFrame(new DispatcherFrame()); } catch (Exception caught) { error = caught; } }); thread.Start(); thread.Join();
        Assert.IsInstanceOfType<InvalidOperationException>(error, "another thread");
    }

    [TestMethod]
    [Timeout(30000)]
    public void ApplicationExitEndsNestedWaits()
    {
        var native = new LoopDispatcher(); _app.AttachDispatcherProvider(native); IMxuiDispatcher dispatcher = _app.Dispatcher;
        var main = Open("main"); var dialog = Create("dialog"); var frame = new DispatcherFrame();
        var closed = dialog.Window.ShowDialogAsync(main.Window);
        dispatcher.Post(() => { _windows.Modal.EndAll(); native.EndFrames(); });
        dispatcher.PushFrame(frame);
        Assert.IsTrue(closed.IsCompleted); Assert.IsFalse(frame.Continue);
    }
}
