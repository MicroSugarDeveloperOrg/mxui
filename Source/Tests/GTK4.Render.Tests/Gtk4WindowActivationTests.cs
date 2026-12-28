using MicroSugar.Mxui.GTK4;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class Gtk4WindowActivationTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void X11NoActivateWindowMapsAndRestoresFocusProtocolAfterHide()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck() || !OperatingSystem.IsLinux())
            Assert.Inconclusive("Requires a GTK4 X11 display on Linux.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new TestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var owner = new Window { Title = "M40 GTK4 owner", Width = 400, Height = 300 };
            using var window = new Window { Title = "M40 GTK4 child", Owner = owner, Width = 320, Height = 240,
                TopMost = true, CanActivate = false };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            if (!native.GetDisplay().GetName().StartsWith(":", StringComparison.Ordinal))
                Assert.Inconclusive("This window-manager protocol is specific to X11.");
            owner.Show();
            window.Show();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(native.GetMapped));
            var surface = native.GetSurface()!.Handle.DangerousGetHandle();
            Assert.IsFalse(HasTakeFocus(surface), "X11 must not ask a nonactivating window to take focus.");

            window.Hide();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => !native.GetMapped()));
            window.CanActivate = true;
            window.ShowActivated = false;
            window.Show();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(native.GetMapped));
            Assert.IsTrue(HasTakeFocus(native.GetSurface()!.Handle.DangerousGetHandle()),
                "Suppressing initial activation still allows subsequent native activation.");
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void CanActivateTogglesOnTheSameMappedSurfaceAndLeavesModalPolicyIntact(bool modal)
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("Requires a GTK4 display.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new TestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Width = 320, Height = 240, ShowActivated = false };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            native.SetModal(modal);
            window.Show();
            Assert.IsTrue(Gtk4TestFrames.WaitUntil(native.GetMapped));
            var surface = native.GetSurface()!.Handle.DangerousGetHandle();
            var x11 = OperatingSystem.IsLinux() && native.GetDisplay().GetName().StartsWith(":", StringComparison.Ordinal);
            CheckPolicy(true);
            window.CanActivate = false;
            CheckPolicy(modal);
            window.CanActivate = true;
            CheckPolicy(true);
            window.CanActivate = false;
            CheckPolicy(modal);

            void CheckPolicy(bool acceptsFocus)
            {
                Assert.IsTrue(native.GetMapped());
                Assert.AreEqual(surface, native.GetSurface()!.Handle.DangerousGetHandle());
                Assert.AreEqual(modal, native.GetModal());
                if (!x11) return; // Wayland checks lifecycle and leaves focus arbitration to the compositor.
                Assert.AreEqual(acceptsFocus, AcceptsInput(surface));
                Assert.AreEqual(acceptsFocus, HasTakeFocus(surface));
            }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private static bool AcceptsInput(nint surface)
    {
        var hints = XGetWMHints(GetXDisplay(GetDisplay(surface)), GetXid(surface));
        if (hints == 0) return true; // ICCCM default when InputHint is absent.
        try
        {
            return (Marshal.ReadIntPtr(hints) & 1) == 0 || Marshal.ReadInt32(hints, IntPtr.Size) != 0;
        }
        finally { XFree(hints); }
    }

    private static bool HasTakeFocus(nint surface)
    {
        var display = GetXDisplay(GetDisplay(surface));
        var takeFocus = XInternAtom(display, "WM_TAKE_FOCUS", 0);
        if (XGetWMProtocols(display, GetXid(surface), out var protocols, out var count) == 0) return false;
        try
        {
            for (int i = 0; i < count; i++)
                if (Marshal.ReadIntPtr(protocols, i * IntPtr.Size) == takeFocus) return true;
            return false;
        }
        finally { XFree(protocols); }
    }

    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_surface_get_display")]
    private static extern nint GetDisplay(nint surface);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_display_get_xdisplay")]
    private static extern nint GetXDisplay(nint display);
    [DllImport("libgtk-4.so.1", EntryPoint = "gdk_x11_surface_get_xid")]
    private static extern nuint GetXid(nint surface);
    [DllImport("libX11.so.6")]
    private static extern nint XInternAtom(nint display, [MarshalAs(UnmanagedType.LPStr)] string name, int onlyIfExists);
    [DllImport("libX11.so.6")]
    private static extern nint XGetWMHints(nint display, nuint window);
    [DllImport("libX11.so.6")]
    private static extern int XGetWMProtocols(nint display, nuint window, out nint protocols, out int count);
    [DllImport("libX11.so.6")]
    private static extern int XFree(nint value);

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
