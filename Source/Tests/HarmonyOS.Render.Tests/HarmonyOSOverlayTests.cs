using MicroSugar.Mxui.HarmonyOS.Rendering;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.HarmonyOS.Render.Tests;

[TestClass, DoNotParallelize]
public sealed class HarmonyOSOverlayTests
{
    [TestMethod]
    public void OverlaySlotsClipOrderAndDetachWithoutDisposingTheView()
    {
        HarmonyOSContext.ResetForTests();
        using var window = new HarmonyOSWindow(91, density: 2);
        HarmonyOSContext.Windows.Register(window);
        try
        {
            using var container = new OhosArkUINode(OhosArkUINodeType.Stack);
            using var surface = new OhosArkUINode(OhosArkUINodeType.XComponent);
            container.AddChild(surface);
            var overlay = new OhosNativeOverlay(container);
            var first = overlay.CreateSlot();
            var second = overlay.CreateSlot();
            using var view = new OhosArkUINode(OhosArkUINodeType.Button);
            using var other = new OhosArkUINode(OhosArkUINodeType.Text);

            Assert.IsFalse(first.Mount(new object(), true));
            Assert.IsTrue(first.Mount(view, true));
            Assert.IsFalse(second.Mount(view, true), "A mounted view belongs to one slot.");
            Assert.IsTrue(second.Mount(other, false));

            first.Update(new(10, 20, 100, 50), new(10, 30, 100, 40), true);
            var inner = view.Parent!;
            var clip = inner.Parent!;
            Assert.AreSame(container, clip.Parent);
            Assert.IsTrue(clip.IsVisible && clip.ClipToBounds == true);
            Assert.AreEqual((20, 60, 200, 80), (clip.LeftPx, clip.TopPx, clip.WidthPx, clip.HeightPx));
            Assert.AreEqual((0, -20, 200, 100), (inner.LeftPx, inner.TopPx, inner.WidthPx, inner.HeightPx));
            Assert.AreEqual((0, 0, 200, 100), (view.LeftPx, view.TopPx, view.WidthPx, view.HeightPx));
            second.Update(new(0, 0, 30, 30), new(0, 0, 30, 30), true);
            Assert.AreEqual(0, other.WidthPx, "Without fill the view keeps the frame of its own handler.");

            first.SetOrder(3);
            second.SetOrder(1);
            Assert.IsTrue(clip.ZIndex > other.Parent!.Parent!.ZIndex && other.Parent.Parent.ZIndex > surface.ZIndex);

            first.Update(new(10, 20, 100, 50), default, false);
            Assert.IsFalse(clip.IsVisible);
            Assert.AreSame(inner, view.Parent);
            overlay.Dispose();
            Assert.IsNull(view.Parent);
            Assert.IsFalse(view.IsDisposed || other.IsDisposed);
            Assert.AreEqual(1, container.Children.Count);
            Assert.ThrowsExactly<ObjectDisposedException>(() => overlay.CreateSlot());
        }
        finally { HarmonyOSContext.ResetForTests(); }
    }

    [TestMethod]
    public void CursorChangesReachTheHostOnce()
    {
        var sent = new List<string>();
        var previous = HarmonyOSHostCommands.Send;
        HarmonyOSHostCommands.Send = (command, _, payload) => { sent.Add($"{command}:{payload}"); return 0; };
        try
        {
            using var host = new OhosRenderSurfaceHost(1, _ => null!, _ => { }, () => { });
            var cursor = host.GetFeature<IRenderSurfaceCursorFeature>()!;
            cursor.SetCursor(CursorShape.Hand);
            cursor.SetCursor(CursorShape.Hand);
            cursor.SetCursor(CursorShape.None);
            cursor.SetCursor(CursorShape.Default);
            CollectionAssert.AreEqual(new[] { "cursor:19,0", "cursor:-1,0", "cursor:0,0" }, sent);
        }
        finally { HarmonyOSHostCommands.Send = previous; }
    }

    [TestMethod]
    public async Task HostRequestsCompleteCancelAndReportMissingHosts()
    {
        var previous = HarmonyOSHostCommands.Send;
        try
        {
            HarmonyOSHostCommands.Send = null;
            await Assert.ThrowsExactlyAsync<NotSupportedException>(() => HarmonyOSHostCommands.RequestAsync("print", ""));
            long id = 0;
            HarmonyOSHostCommands.Send = (_, request, _) => { id = request; return 0; };
            var reply = HarmonyOSHostCommands.RequestAsync("print", "");
            Assert.IsTrue(HarmonyOSAsyncRequests.Complete(id, 1, "done"));
            Assert.AreEqual(new HarmonyOSAsyncResponse(1, "done"), await reply);
            using var cancel = new CancellationTokenSource();
            var canceled = HarmonyOSHostCommands.RequestAsync("print", "", cancel.Token);
            cancel.Cancel();
            await Assert.ThrowsExactlyAsync<OperationCanceledException>(() => canceled);
            Assert.IsFalse(HarmonyOSAsyncRequests.Complete(id, 0, null));
        }
        finally { HarmonyOSHostCommands.Send = previous; }
    }
}
