using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Keeps the default main context on the test thread, as Gtk.Application does for an application.
/// The tests pump the context by hand; without an owner between two turns, GirCore destroys collected
/// GTK objects on the finalizer thread while the test uses GTK.
/// GirCore also ends the process when a native callback throws; here the exception fails the test instead.
/// </summary>
[TestClass]
public static class Gtk4MainContextOwnership
{
    private static readonly ConcurrentQueue<Exception> CallbackFailures = new();
    private static int _thread;

    [GlobalTestInitialize]
    public static void Own(TestContext context)
    {
        CallbackFailures.Clear();
        // GdkPixbuf contracts must also run without a display.
        if (context.FullyQualifiedTestClassName == typeof(global::GTK4.Render.Tests.PlatformImageCodecTests).FullName) return;
        Gtk.Module.Initialize();
        GLib.UnhandledException.SetHandler(CallbackFailures.Enqueue); // Every test: starting an application replaces it.
        if (_thread == Environment.CurrentManagedThreadId) return;
        Assert.IsTrue(SpinWait.SpinUntil(() => GLib.MainContext.Default().Acquire(), 5000),
            $"The default main context belongs to another thread. Test thread={Environment.CurrentManagedThreadId}, owner={_thread}.");
        _thread = Environment.CurrentManagedThreadId;
    }

    [GlobalTestCleanup]
    public static void ReportCallbackFailures(TestContext _)
    {
        if (!CallbackFailures.IsEmpty) Assert.Fail("A native callback threw: " + string.Join(Environment.NewLine, CallbackFailures));
    }
}

[TestClass, DoNotParallelize]
public sealed class Gtk4CollectedObjectTests
{
    private static readonly ConcurrentQueue<int> Threads = new();
    private static readonly ConcurrentDictionary<nint, string> Alive = new();
    private static readonly WeakNotify Destroyed = (data, instance) => { Threads.Enqueue(Environment.CurrentManagedThreadId); Alive.TryRemove(instance, out _); };

    [TestMethod]
    public void CollectedObjectsAreDestroyedOnTheThreadThatOwnsTheMainContext()
    {
        Threads.Clear();
        Drop();
        for (var i = 0; i < 4; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        var context = GLib.MainContext.Default();
        for (var i = 0; i < 500 && context.Pending(); i++) context.Iteration(false);
        Assert.IsTrue(Threads.Count > 0, "The collected objects must reach native destruction.");
        CollectionAssert.AreEqual(new[] { Environment.CurrentManagedThreadId }, Threads.Distinct().ToArray());
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public async Task TheApplicationOwnsTheMainContextFromStartToStop()
    {
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var context = GLib.MainContext.Default();
        IApplicationLifeCycle life = new MicroSugar.Mxui.GTK4.ApplicationLifeCycle();
        context.Release(); // The fixture's own hold would hide the application's.
        try
        {
            Assert.IsFalse(context.IsOwner());
            Assert.IsTrue(await life.OnStarting());
            Assert.IsTrue(context.IsOwner(), "Windows are prepared before Gtk.Application.Run.");
            Assert.IsTrue(await life.OnStopping());
            Assert.IsTrue(context.IsOwner(), "Windows are retired after Gtk.Application.Run.");
            Assert.IsTrue(await life.OnStopped());
            Assert.IsFalse(context.IsOwner());
        }
        finally { Assert.IsTrue(context.Acquire()); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(true)]
    [DataRow(false)]
    public void WidgetsOfAClosedWindowAreDestroyedOnTheUiThread(bool closeWindow)
    {
        // signal arguments keep their sender alive until they are finalized, on another thread.
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        Threads.Clear();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<ReportingApp>().UseGTK4().Build(); app.ExitMode = AppExitMode.Never;
            using var main = new Window(); main.Show(); // the application keeps its first window
            Alive.Clear(); var watched = OpenAndRemove(closeWindow ? null : main); var context = GLib.MainContext.Default(); var ui = Environment.CurrentManagedThreadId;
            for (var round = 0; round < 40 && (Threads.Count < watched || Gtk4RetiredWidgets.Count != 0); round++)
            {
                GC.Collect(); GC.WaitForPendingFinalizers();
                for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
            }
            Assert.AreEqual(watched, Threads.Count, "Still alive: " + string.Join(", ", Alive.Select(static item => $"{item.Value} with {Marshal.ReadInt32(item.Key, IntPtr.Size)} references")));
            CollectionAssert.AreEqual(new[] { ui }, Threads.Distinct().ToArray());
            Assert.AreEqual(0, Gtk4RetiredWidgets.Count);
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int OpenAndRemove(Window? keep)
    {
        var button = new Button(); var inner = new StackPanel(); inner.Children.Add(button);
        var outer = new StackPanel(); outer.Children.Add(inner); var root = new StackPanel(); root.Children.Add(outer);
        var window = keep ?? new Window(); window.Content = root; window.Show();
        var context = GLib.MainContext.Default(); for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
        var watched = new List<Gtk.Widget> { Native(outer), Native(inner), Native(button) }; if (keep is null) watched.Add(Native(window));
        foreach (var widget in watched)
        {
            var handle = widget.Handle.DangerousGetHandle(); Alive[handle] = widget.GetType().Name;
            if (OperatingSystem.IsWindows()) AddWeakReferenceWindows(handle, Destroyed, 0); else AddWeakReferenceUnix(handle, Destroyed, 0);
            widget.OnNotify += static (_, _) => { }; // what any application may do
            for (var i = 0; i < 5; i++) widget.SetTooltipText("tip " + i);
        }
        if (keep is null) window.Close(); else root.Children.Remove(outer);
        for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
        outer.Dispose(); inner.Dispose(); button.Dispose(); if (keep is null) { root.Dispose(); window.Dispose(); }
        return watched.Count;
        static Gtk.Widget Native(IVirtualView view) => (Gtk.Widget)view.Handler!.PlatformView!.View!;
    }

    // a view nobody uses any more is collected without Dispose. A native signal that holds its handler prevents that.
    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow("StackPanel", false)]
    [DataRow("StackPanel", true)]
    [DataRow("Grid", false)]
    [DataRow("Grid", true)]
    [DataRow("Canvas", false)]
    [DataRow("Canvas", true)]
    [DataRow("Button", false)]
    [DataRow("Button", true)]
    [DataRow("TextBlock", false)]
    [DataRow("TextBlock", true)]
    [DataRow("TextBox", false)]
    [DataRow("TextBox", true)]
    [DataRow("Image", false)]
    [DataRow("Image", true)]
    [DataRow("ScrollViewer", false)]
    [DataRow("ScrollViewer", true)]
    [DataRow("DrawingContentView", false)]
    [DataRow("DrawingContentView", true)]
    public void AnUnusedViewIsCollectedWithoutDispose(string kind, bool shown)
    {
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        Threads.Clear(); Alive.Clear();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<ReportingApp>().UseRender().UseGTK4().Build(); app.ExitMode = AppExitMode.Never;
            using var main = new Window { Content = new StackPanel() }; main.Show();
            var view = CreateAndForget(kind, shown ? (StackPanel)main.Content! : null); var context = GLib.MainContext.Default();
            for (var round = 0; round < 20 && (view.IsAlive || !Alive.IsEmpty || Gtk4RetiredWidgets.Count != 0); round++)
            {
                GC.Collect(); GC.WaitForPendingFinalizers();
                for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
            }
            Assert.IsFalse(view.IsAlive, "The view is still referenced.");
            Assert.IsEmpty(Alive, "The native widget still exists.");
            CollectionAssert.AreEqual(new[] { Environment.CurrentManagedThreadId }, Threads.Distinct().ToArray());
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void APanelReportsEachPointerEventOnceAndNoneAfterItsHandlerDisconnects()
    {
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<ReportingApp>().UseGTK4().Build(); app.ExitMode = AppExitMode.Never;
            using var panel = new StackPanel(); var phases = new List<PointerPhase>();
            panel.PointerEntered += (_, e) => phases.Add(e.Phase); panel.PointerMoved += (_, e) => phases.Add(e.Phase); panel.PointerExited += (_, e) => phases.Add(e.Phase);
            var handler = panel.Handler!; var widget = (Gtk.Widget)handler.PlatformView!.View!;
            foreach (var motion in Controllers(widget).OfType<Gtk.EventControllerMotion>().ToArray()) Emit(motion);
            CollectionAssert.AreEqual(new[] { PointerPhase.Entered, PointerPhase.Moved, PointerPhase.Exited }, phases);

            var motions = Controllers(widget).OfType<Gtk.EventControllerMotion>().ToArray(); Assert.IsNotEmpty(motions);
            phases.Clear(); handler.DisconnectHandler(); foreach (var motion in motions) Emit(motion); Assert.IsEmpty(phases);
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }

        static IEnumerable<GObject.Object> Controllers(Gtk.Widget widget)
        {
            var list = widget.ObserveControllers();
            for (uint i = 0; i < list.GetNItems(); i++) if (list.GetObject(i) is { } item) yield return item;
        }
        static void Emit(GObject.Object motion)
        {
            Signal(motion, "enter", new GObject.Value(4d), new GObject.Value(5d)); Signal(motion, "motion", new GObject.Value(6d), new GObject.Value(7d)); Signal(motion, "leave");
        }
        static void Signal(GObject.Object target, string name, params GObject.Value[] arguments)
        {
            var id = GObject.Functions.SignalLookup(name, Gtk.EventControllerMotion.GetGType()); Assert.AreNotEqual(0u, id);
            var values = new[] { new GObject.Value(target) }.Concat(arguments).ToArray();
            var data = values.Select(static value => Marshal.PtrToStructure<GObject.Internal.ValueData>(value.Handle.DangerousGetHandle())).ToArray();
            if (OperatingSystem.IsWindows()) EmitWindows(data, id, 0, 0); else EmitUnix(data, id, 0, 0);
            foreach (var value in values) value.Dispose();
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CreateAndForget(string kind, StackPanel? parent)
    {
        View view = kind switch
        {
            "StackPanel" => new StackPanel(), "Grid" => new Grid(), "Canvas" => new Canvas(), "Button" => new Button { Content = "x" },
            "TextBlock" => new TextBlock { Text = "x" }, "TextBox" => new TextBox { Text = "x" }, "Image" => new Image(), "ScrollViewer" => new ScrollViewer(),
            "DrawingContentView" => new Rendering.Hosting.DrawingContentView(new DrawControls.DrawingScene(null)
                { Content = new DrawControls.DrawingStack { Children = { new DrawControls.DrawingButton { Content = "x" }, new DrawControls.DrawingTextBox { Text = "x" }, new DrawControls.DrawingCheckBox(), new DrawControls.DrawingSlider() } } }) { Width = 200, Height = 100 },
            _ => throw new ArgumentException(kind)
        };
        view.Background = new Media.SolidColorBrush(Media.Colors.Red);
        var handle = ((Gtk.Widget)view.Handler!.PlatformView!.View!).Handle.DangerousGetHandle(); Alive[handle] = kind;
        if (OperatingSystem.IsWindows()) AddWeakReferenceWindows(handle, Destroyed, 0); else AddWeakReferenceUnix(handle, Destroyed, 0);
        if (parent is not null)
        {
            var context = GLib.MainContext.Default(); parent.Children.Add(view);
            for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
            parent.Children.Remove(view);
            for (var i = 0; i < 200 && context.Pending(); i++) context.Iteration(false);
        }
        return new WeakReference(view);
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void DisposingAShownWindowDestroysIt()
    {
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            var app = ApplicationBuilder.UseMxuiApp<ReportingApp>().UseGTK4().Build(); app.ExitMode = AppExitMode.Never;
            var before = Gtk.Window.GetToplevels().GetNItems();
            var window = new Window(); window.Show(); Assert.AreEqual(before + 1, Gtk.Window.GetToplevels().GetNItems());
            window.Dispose(); Assert.AreEqual(before, Gtk.Window.GetToplevels().GetNItems());
            window = new Window(); window.Show(); window.Close(); window.Dispose(); Assert.AreEqual(before, Gtk.Window.GetToplevels().GetNItems());
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod]
    public void ACallbackFailureReachesTheApplicationBeforeTheProcessEnds()
    {
        var steps = new List<string>();
        var app = new ReportingApp();
        var error = new InvalidOperationException("callback");
        app.Reported = value => steps.Add(ReferenceEquals(value, error) ? "reported" : "other");
        MicroSugar.Mxui.GTK4.ApplicationLifeCycle.EndAfterCallbackFailure(error, app, code => steps.Add("exit " + code));
        CollectionAssert.AreEqual(new[] { "reported", "exit 1" }, steps);

        // A failing OnError, and a second failure while OnError still runs, must not keep the process alive.
        steps.Clear();
        app.Reported = _ =>
        {
            steps.Add("reported");
            MicroSugar.Mxui.GTK4.ApplicationLifeCycle.EndAfterCallbackFailure(error, app, code => steps.Add("nested exit " + code));
            throw new InvalidOperationException("OnError");
        };
        MicroSugar.Mxui.GTK4.ApplicationLifeCycle.EndAfterCallbackFailure(error, app, code => steps.Add("exit " + code));
        CollectionAssert.AreEqual(new[] { "reported", "nested exit 1", "exit 1" }, steps);

        steps.Clear();
        MicroSugar.Mxui.GTK4.ApplicationLifeCycle.EndAfterCallbackFailure(error, null, code => steps.Add("exit " + code));
        CollectionAssert.AreEqual(new[] { "exit 1" }, steps);
    }

    private sealed class ReportingApp : MxuiApplication
    {
        internal Action<Exception> Reported = static _ => { };
        protected override void OnError(Exception error) => Reported(error);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Drop()
    {
        for (var i = 0; i < 20; i++)
        {
            var list = Gio.ListStore.New(GObject.Object.GetGType());
            var handle = list.Handle.DangerousGetHandle();
            if (OperatingSystem.IsWindows()) AddWeakReferenceWindows(handle, Destroyed, 0);
            else AddWeakReferenceUnix(handle, Destroyed, 0);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void WeakNotify(nint data, nint instance);
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_signal_emitv", CallingConvention = CallingConvention.Cdecl)]
    private static extern void EmitWindows([In] GObject.Internal.ValueData[] values, uint signal, uint detail, nint result);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_signal_emitv", CallingConvention = CallingConvention.Cdecl)]
    private static extern void EmitUnix([In] GObject.Internal.ValueData[] values, uint signal, uint detail, nint result);
    [DllImport("libgobject-2.0-0.dll", EntryPoint = "g_object_weak_ref", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AddWeakReferenceWindows(nint instance, WeakNotify notify, nint data);
    [DllImport("libgobject-2.0.so.0", EntryPoint = "g_object_weak_ref", CallingConvention = CallingConvention.Cdecl)]
    private static extern void AddWeakReferenceUnix(nint instance, WeakNotify notify, nint data);
}
