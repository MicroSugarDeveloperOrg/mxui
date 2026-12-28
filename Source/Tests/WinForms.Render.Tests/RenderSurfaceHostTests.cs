using System.Drawing;
using System.Reflection;
using System.Windows.Forms;
using Panel = System.Windows.Forms.Panel;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.NativeWindows;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.WinForms.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class RenderSurfaceHostTests
{
    [TestMethod]
    public void NativePaintRaisesExposeWithoutReportingALifecycleChange()
    {
        using var host = new WinFormsRenderSurfaceHost(); host.SetFrame(new Rect(0, 0, 16, 16));
        using var bitmap = new Bitmap(16, 16); using var graphics = Graphics.FromImage(bitmap);
        using var args = new PaintEventArgs(graphics, new Rectangle(2, 3, 5, 6));
        var changed = 0; var exposed = 0; var frames = 0;
        Rect? clip = null;
        host.StateChanged += (_, _) => changed++;
        host.Exposed += (_, e) => { exposed++; clip = e.Bounds; };
        host.Frame += (_, _) => frames++;
        var paint = typeof(WinFormsRenderSurfaceHost).GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<object?, PaintEventArgs>>(host);
        paint(null, args);
        Assert.AreEqual(0, changed); Assert.AreEqual(1, exposed); Assert.AreEqual(1, frames);
        Assert.AreEqual(new Rect(2 / host.Info.ScaleX, 3 / host.Info.ScaleY,
            5 / host.Info.ScaleX, 6 / host.Info.ScaleY), clip);
    }
    [TestMethod]
    public void NativeParentDisposalAlsoDisposesSurfaceHost()
    {
        var host = new WinFormsRenderSurfaceHost();
        using var scene = new DrawingScene();
        host.SetSemanticRoot(scene);
        using var parent = new System.Windows.Forms.Panel();
        var surface = (Control)host.PlatformView.View!;
        parent.Controls.Add(surface);
        parent.Dispose();
        Assert.IsTrue(surface.IsDisposed);
        Assert.IsTrue(host.PlatformView.IsDisposed);
        Assert.IsFalse(host.IsAvailable);
        host.Dispose();
    }

    private static readonly BindingFlags HostFields = BindingFlags.Instance | BindingFlags.NonPublic;

    private static WindowsDisplayFrameClock GetClock(WinFormsRenderSurfaceHost host)
        => (WindowsDisplayFrameClock)typeof(WinFormsRenderSurfaceHost).GetField("_displayClock", HostFields)!.GetValue(host)!;

    private static object? GetFrameRequest(WinFormsRenderSurfaceHost host)
    {
        var requests = typeof(WinFormsRenderSurfaceHost).GetField("_frameRequest", HostFields)!.GetValue(host)!;
        return requests.GetType().GetField("_current", HostFields)!.GetValue(requests);
    }

    [TestMethod]
    public void LateTickCannotStopReplacementRequest()
    {
        using var host = new WinFormsRenderSurfaceHost();
        var clock = GetClock(host);
        var tick = typeof(WinFormsRenderSurfaceHost).GetMethod("OnTick", HostFields)!.CreateDelegate<Action<object>>(host);
        host.RequestFrame();
        var old = GetFrameRequest(host);
        Assert.IsNotNull(old);
        host.CancelFrame();
        host.RequestFrame();
        var current = GetFrameRequest(host);
        Assert.IsNotNull(current);
        Assert.AreNotSame(old, current);

        tick(old);
        Assert.IsTrue(clock.IsPending);
        Assert.AreSame(current, GetFrameRequest(host));
        tick(current);
        Assert.IsFalse(clock.IsPending);
        Assert.IsNull(GetFrameRequest(host));
        tick(old);
        Assert.IsFalse(clock.IsPending);
    }

    [TestMethod]
    public void FailedDisposeNotificationStillDisposesControlAndDisplayClockOnce()
    {
        var host = new WinFormsRenderSurfaceHost();
        var control = (Control)host.PlatformView.View!;
        var clock = GetClock(host);
        var releases = 0;
        control.Disposed += (_, _) => releases++;
        var calls = 0;
        var expected = new InvalidOperationException("detach failed");
        host.StateChanged += (_, _) =>
        {
            calls++;
            Assert.IsFalse(host.IsAvailable);
            Assert.IsFalse(control.IsDisposed); // Detach precedes native target destruction.
            host.Dispose();
            host.RequestFrame();
            Assert.IsFalse(clock.IsPending);
            throw expected;
        };
        host.RequestFrame();
        Assert.IsTrue(clock.IsPending);
        var error = Assert.ThrowsExactly<InvalidOperationException>(host.Dispose);
        Assert.AreSame(expected, error);
        Assert.IsTrue(control.IsDisposed);
        Assert.IsFalse(clock.IsPending);
        Assert.ThrowsExactly<ObjectDisposedException>(() => clock.RequestFrame(1, () => { }, _ => { }));
        Assert.AreEqual(1, releases);
        host.Dispose();
        host.RequestFrame();
        Assert.AreEqual(1, calls);
        Assert.AreEqual(1, releases);
        Assert.IsNull(typeof(WinFormsRenderSurfaceHost).GetField("StateChanged", HostFields)!.GetValue(host));
    }

    [TestMethod]
    public void DestroyNotificationFailureStillRaisesNativeHandleDestroyed()
    {
        using var host = new WinFormsRenderSurfaceHost();
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var control = (Control)typeof(WinFormsRenderSurfaceHost).GetField("_control", flags)!.GetValue(host)!;
        var calls = 0;
        control.HandleDestroyed += (_, _) => calls++;
        var expected = new InvalidOperationException("detach failed");
        EventHandler fail = (_, _) => throw expected;
        host.StateChanged += fail;
        var destroying = control.GetType().GetMethod("OnHandleDestroyed", flags)!
            .CreateDelegate<Action<EventArgs>>(control);
        var error = Assert.ThrowsExactly<InvalidOperationException>(() => destroying(EventArgs.Empty));
        host.StateChanged -= fail;
        Assert.AreSame(expected, error);
        Assert.AreEqual(1, calls);
        Assert.IsFalse(host.IsAvailable);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void FailedPaintReleasesSessionAndAllowsNextFrame(bool failExposeNotification)
    {
        using var host = new WinFormsRenderSurfaceHost();
        host.SetFrame(new Rect(0, 0, 16, 16));
        using var bitmap = new Bitmap(16, 16);
        using var graphics = Graphics.FromImage(bitmap);
        using var args = new PaintEventArgs(graphics, new Rectangle(0, 0, 16, 16));
        // Invoke the actual host paint handler without a visible window or message loop.
        var paint = typeof(WinFormsRenderSurfaceHost)
            .GetMethod("OnPaint", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<Action<object?, PaintEventArgs>>(host);
        var expected = new InvalidOperationException("render callback failed");
        IDrawingSession? abandoned = null;
        EventHandler fail = (_, _) =>
        {
            abandoned = host.BeginDraw();
            abandoned.Context.Save();
            throw expected;
        };
        EventHandler<RenderSurfaceExposeEventArgs> exposeFail = (sender, e) => fail(sender, e);
        if (failExposeNotification) host.Exposed += exposeFail;
        else host.Frame += fail;

        Exception? reported = null;
        var failureNotifications = 0;
        host.StateChanged += (_, _) =>
        {
            if (host.LastError is not { } error) return;
            reported = error;
            failureNotifications++;
        };
        paint(null, args);
        Assert.AreEqual(1, failureNotifications);
        Assert.AreSame(expected, reported);
        Assert.AreSame(expected, host.LastError);
        Assert.IsFalse(host.IsAvailable);
        Assert.IsFalse(host.IsRecoveryReady);
        Assert.IsNotNull(abandoned);
        Assert.ThrowsExactly<ObjectDisposedException>(() => { _ = abandoned.Context; });
        Assert.ThrowsExactly<InvalidOperationException>(() => { _ = host.Graphics; });
        if (failExposeNotification) host.Exposed -= exposeFail;
        else host.Frame -= fail;
        Assert.IsTrue(host.RequestRecovery());
        Assert.IsNull(host.LastError);
        Assert.IsTrue(host.IsRecoveryReady);

        var frames = 0;
        host.Frame += (_, _) =>
        {
            frames++;
            paint(null, args); // Nested Paint must not replace the active Graphics/session.
            using var session = host.BeginDraw();
            session.Context.FillRectangle(new Rect(0, 0, 4, 4), Media.Colors.White);
        };
        paint(null, args);
        Assert.AreEqual(1, frames);
        Assert.AreEqual(Color.White.ToArgb(), bitmap.GetPixel(1, 1).ToArgb());
        Assert.ThrowsExactly<InvalidOperationException>(() => host.BeginDraw());
    }
}
