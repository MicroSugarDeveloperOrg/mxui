using MicroSugar.Mxui.GTK;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class GtkWindowActivationTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void ModelessFocusHintsAreIndependentAndModalShowIgnoresThem()
    {
        Gtk.Application.Init();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new TestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var owner = new Window { Width = 400, Height = 300 };
            using var window = new Window { Owner = owner, TopMost = true, Width = 320, Height = 240, ShowActivated = false };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            owner.Show();
            window.Show();
            Assert.IsTrue(native.Visible);
            Assert.IsTrue(native.AcceptFocus);
            Assert.IsFalse(native.FocusOnMap);

            window.Hide();
            window.CanActivate = false;
            window.ShowActivated = true;
            window.Show();
            Assert.IsTrue(native.Visible);
            Assert.IsFalse(native.AcceptFocus);
            Assert.IsFalse(native.FocusOnMap);

            window.Hide();
            native.Modal = true;
            window.ShowActivated = false;
            window.Show();
            Assert.IsTrue(native.Visible);
            Assert.IsTrue(native.AcceptFocus);
            Assert.IsTrue(native.FocusOnMap);
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    [DataRow(false)]
    [DataRow(true)]
    public void CanActivateTogglesOnTheSameVisibleWindowWithoutChangingFocusOnMap(bool modal)
    {
        Gtk.Application.Init();
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new TestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Width = 320, Height = 240, ShowActivated = false };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            native.Modal = modal;
            window.Show();
            var surface = native.Window;
            Assert.IsNotNull(surface);
            Assert.IsTrue(native.AcceptFocus);
            Assert.AreEqual(modal, native.FocusOnMap);

            window.CanActivate = false;
            Assert.AreEqual(modal, native.AcceptFocus);
            Assert.AreEqual(modal, native.FocusOnMap);
            window.CanActivate = true;
            Assert.IsTrue(native.AcceptFocus);
            Assert.AreEqual(modal, native.FocusOnMap);
            window.CanActivate = false;
            Assert.AreEqual(modal, native.AcceptFocus);
            Assert.IsTrue(native.Visible);
            Assert.AreEqual(surface.Handle, native.Window.Handle);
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
