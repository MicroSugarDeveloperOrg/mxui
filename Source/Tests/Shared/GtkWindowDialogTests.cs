#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
#else
using MicroSugar.Mxui.GTK;
#endif

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class GtkWindowDialogTests
{
#if !MXUI_TEST_GTK4
    [TestMethod, TestCategory("GtkDisplay")]
    public void BlockingPreservesNativeSensitivityAndApplicationChanges() => Run(() =>
    {
        using var owner = new Window();
        using var dialog = new Window();
        owner.Show();
        var handle = Native(owner).Handle;
        var closed = dialog.ShowDialogAsync(owner);
        Assert.AreNotEqual(0, A3.gtk_widget_get_sensitive(handle));
        A3.gtk_widget_set_sensitive(handle, 0);
        A3.gtk_widget_set_sensitive(handle, 1);
        Assert.IsFalse(Enabled(owner));
        A3.gtk_widget_set_sensitive(handle, 0);
        dialog.Close();
        Assert.IsTrue(closed.IsCompletedSuccessfully);
        Assert.AreEqual(0, A3.gtk_widget_get_sensitive(handle));
        A3.gtk_widget_set_sensitive(handle, 1);
        Assert.IsTrue(Enabled(owner));
    });
#endif

    [TestMethod, TestCategory("GtkDisplay")]
    public void ClosingOneOwnerLeavesTheOtherDialogOpen() => Run(() =>
    {
        using var a = new Window();
        using var b = new Window();
        using var first = new Window();
        using var second = new Window();
        a.Show();
        b.Show();
        var left = first.ShowDialogAsync(a, WindowModality.Owner);
        var right = second.ShowDialogAsync(b, WindowModality.Owner);
        var closedBeforeOwner = false;
        a.Closed += (_, _) => closedBeforeOwner = left.IsCompletedSuccessfully;
        a.Close();
        Assert.IsTrue(closedBeforeOwner);
        Assert.IsFalse(right.IsCompleted);
        Assert.IsFalse(Enabled(b));
        second.Close();
        Assert.IsTrue(right.IsCompletedSuccessfully);
        Assert.IsTrue(Enabled(b));
    });

    [TestMethod, TestCategory("GtkDisplay")]
    public void NestedScopesRestoreOnlyWindowsThatTheDialogDisabled() => Run(() =>
    {
        using var owner = new Window();
        using var other = new Window();
        using var disabled = new Window();
        using var outer = new Window();
        using var inner = new Window();
        owner.Show();
        other.Show();
        disabled.Show();
#if MXUI_TEST_GTK4
        Native(disabled).Sensitive = false;
#else
        A3.gtk_widget_set_sensitive(Native(disabled).Handle, 0);
#endif
        var first = outer.ShowDialogAsync(owner, WindowModality.Owner);
        Assert.IsFalse(Enabled(owner));
        Assert.IsTrue(Enabled(other));
        var second = inner.ShowDialogAsync(outer);
        Assert.IsFalse(Enabled(outer));
        Assert.IsFalse(Enabled(other));
        Assert.IsTrue(Enabled(inner));
        inner.Close();
        Assert.IsTrue(second.IsCompletedSuccessfully);
        Assert.IsFalse(first.IsCompleted);
        Assert.IsFalse(Enabled(owner));
        Assert.IsTrue(Enabled(outer));
        Assert.IsTrue(Enabled(other));
        Assert.IsFalse(Enabled(disabled));
        outer.Close();
        Assert.IsTrue(first.IsCompletedSuccessfully);
        Assert.IsTrue(Enabled(owner));
    });

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeCloseIsBlockedButCodeClosesDialogBeforeOwner() => Run(() =>
    {
        using var owner = new Window();
        using var dialog = new Window();
        owner.Show();
        var closed = dialog.ShowDialogAsync(owner);
        var order = new List<string>();
        var closing = 0;
        owner.Closing += (_, args) => args.Cancel = ++closing == 1;
        owner.Closed += (_, _) => order.Add("owner");
        dialog.Closed += (_, _) => order.Add("dialog");
#if MXUI_TEST_GTK4
        Native(owner).Close();
#else
        A3.gtk_window_close(Native(owner).Handle);
        for (int i = 0; i < 100 && Gtk.Application.EventsPending(); i++) Gtk.Application.RunIteration(false);
#endif
        Assert.AreEqual(0, closing, "A native close request must not reach the application.");
        owner.Close();
        Assert.AreEqual(1, closing, "Application code can still request close and cancel it.");
        Assert.IsFalse(Enabled(owner));
        Assert.AreEqual(0, order.Count);
        Assert.IsFalse(closed.IsCompleted);
        owner.Close();
        CollectionAssert.AreEqual(new[] { "dialog", "owner" }, order);
        Assert.IsTrue(closed.IsCompletedSuccessfully);
    });

    [TestMethod, TestCategory("GtkDisplay")]
    public void NestedWaitDispatchesQueuedWorkAndWakesFromAnotherThread() => Run(() =>
    {
        var dispatcher = MxuiApplication.SharedApplication!.Dispatcher;
        Assert.IsTrue(dispatcher.SupportsNestedFrames());
        var outer = new DispatcherFrame();
        var inner = new DispatcherFrame();
        // MSTest Timeout would move the test away from GTK's owning thread.
        var expired = 0;
        using var watchdog = new Timer(_ =>
        {
            Interlocked.Exchange(ref expired, 1);
            inner.Continue = false;
            outer.Continue = false;
        }, null, 10000, Timeout.Infinite);
        var order = new List<int>();
        dispatcher.Post(() =>
        {
            order.Add(1);
            dispatcher.PushFrame(inner);
            order.Add(3);
            outer.Continue = false;
        });
        dispatcher.Post(() =>
        {
            order.Add(2);
            new Thread(() => inner.Continue = false).Start();
        });
        dispatcher.PushFrame(outer);
        Assert.AreEqual(0, Volatile.Read(ref expired));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, order);
    });

    private static Gtk.Window Native(Window window) => (Gtk.Window)window.Handler!.PlatformView!.View!;
#if MXUI_TEST_GTK4
    private static bool Enabled(Window window)
    {
        var native = Native(window);
        if (!native.Sensitive) return false;
        using var controllers = native.ObserveControllers();
        for (uint i = 0; i < controllers.GetNItems(); i++)
            if (controllers.GetObject(i) is Gtk.EventControllerLegacy controller &&
                controller.GetPropagationPhase() == Gtk.PropagationPhase.Capture) return false;
        return true;
    }
#else
    private static bool Enabled(Window window) =>
        A3.gtk_widget_get_sensitive(Native(window).Handle) != 0 &&
        !WindowHandler.IsInputBlocked(Native(window).Handle);
#endif

    private static void Run(Action action)
    {
#if MXUI_TEST_GTK4
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("Requires a GTK4 display.");
#else
        Gtk.Application.Init();
#endif
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new TestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            action();
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
