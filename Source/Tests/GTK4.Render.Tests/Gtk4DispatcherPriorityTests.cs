using System.Diagnostics;
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class Gtk4DispatcherPriorityTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ContinuationsAndFramesBothRunWhileSlowFramesAndPostsStayReady()
    {
        RequireDisplay();
        var dispatcher = new MxuiDispatcher();
        var previous = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(null);
        using var scope = dispatcher.EnterSynchronizationContext();
        var continuationContext = SynchronizationContext.Current!;
        var frames = 0;
        var callbacks = 0;
        var postDelivered = false;
        var keepPosting = true;
        var context = GLib.MainContext.Default();
        var frameSource = GLib.Functions.IdleAdd(120, () =>
        {
            Thread.Sleep(25);
            frames++;
            return true;
        });
        Assert.AreNotEqual(0u, frameSource);
        void Repost(object? state)
        {
            callbacks++;
            if (keepPosting) continuationContext.Post(Repost, null);
        }

        async Task DelayOnUiThread()
        {
            await Task.Delay(40);
            Assert.IsFalse(dispatcher.IsInvokeRequired);
        }

        // Put the worker post and the timer behind a burst as well as a
        // callback that continuously posts its successor.
        for (var i = 0; i < 384; i++) continuationContext.Post(static _ => { }, null);
        var delay = DelayOnUiThread();
        continuationContext.Post(Repost, null);
        Task.Run(() => dispatcher.Invoke(() => postDelivered = true)).GetAwaiter().GetResult();

        try
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < TimeSpan.FromSeconds(2) && !(delay.IsCompleted && postDelivered && frames >= 4 && callbacks >= 4))
                context.Iteration(false);

            Assert.IsTrue(postDelivered, "The frame source is still ready when the worker post executes.");
            Assert.IsTrue(delay.IsCompleted, "The UI continuation completes before the frame source is retired.");
            delay.GetAwaiter().GetResult();
            Assert.IsGreaterThanOrEqualTo(4, frames, "A continuously posted callback cannot exhaust the main-loop turn.");
            Assert.IsGreaterThanOrEqualTo(4, callbacks);
        }
        finally
        {
            keepPosting = false;
            GLib.Functions.SourceRemove(frameSource);
            for (var i = 0; i < 12 && (context.Pending() || !delay.IsCompleted); i++) context.Iteration(false);
            scope.Dispose();
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void CursorRequestedDuringDrawCommitsOnlyTheLatestShapeAfterDrawing()
    {
        RequireDisplay();
        using var window = Gtk.Window.New();
        using var host = new Gtk4RenderSurfaceHost();
        var overlay = (Gtk.Overlay)host.PlatformView.View!;
        var area = (Gtk.DrawingArea)overlay.Child!;
        window.SetChild(overlay);
        window.SetDefaultSize(360, 220);

        var notifications = new List<string?>();
        var asked = false;
        string? whileDrawing = null;
        area.OnNotify += (_, args) =>
        {
            if (args.Pspec.GetName() == "cursor") notifications.Add(area.GetCursor()?.GetName());
        };
        host.Frame += (_, _) =>
        {
            if (asked) return;
            asked = true;
            host.SetCursor(CursorShape.IBeam);
            host.SetCursor(CursorShape.Cross);
            host.SetCursor(CursorShape.Cross);
            whileDrawing = area.GetCursor()?.GetName();
        };

        try
        {
            window.Present();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => asked && area.GetCursor()?.GetName() == "crosshair"));
            Assert.IsNull(whileDrawing, "GTK continues its native snapshot after the managed draw returns.");
            CollectionAssert.AreEqual(new[] { "crosshair" }, notifications);
        }
        finally { window.Close(); }
    }

    [TestMethod]
    public void DeferredNativeWorkYieldsWithMoreCallbacksWaiting()
    {
        var turns = new Queue<Action>();
        var calls = new List<int>();
        using var setup = Gtk4NativeDrawingPhase.OverridePostForTesting(turns.Enqueue);

        using (Gtk4NativeDrawingPhase.Enter())
            for (var i = 0; i < 24; i++)
            {
                var index = i;
                Gtk4NativeDrawingPhase.Run(() => calls.Add(index));
            }

        Assert.HasCount(0, calls);
        turns.Dequeue()();
        Assert.IsTrue(calls.Count > 0 && calls.Count < 24);
        Assert.HasCount(1, turns, "Keep only one continuation of the native work queue.");
        while (turns.Count != 0) turns.Dequeue()();
        CollectionAssert.AreEqual(Enumerable.Range(0, 24).ToArray(), calls);
    }

    private static void RequireDisplay()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
    }
}
