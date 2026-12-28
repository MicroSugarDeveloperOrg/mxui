using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4WindowOwnerTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void OwnerMapsToTransientForAndCanDetachWithoutClosingItsOwner()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new OwnerTestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var owner = new Window(); using var owned = new Window { Owner = owner };
            var native = (Gtk.Window)owned.Handler!.PlatformView!.View!;
            var ownerNative = (Gtk.Window)owner.Handler!.PlatformView!.View!;
            Assert.AreSame(ownerNative, native.GetTransientFor()); Assert.IsTrue(((INativeWindowOwner)owned.Handler!).HasNativeOwner);
            owned.Owner = null;
            Assert.IsNull(native.GetTransientFor()); Assert.IsFalse(((INativeWindowOwner)owned.Handler!).HasNativeOwner);
            owned.Owner = owner; Assert.AreSame(ownerNative, native.GetTransientFor());
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void WidthAndHeightResizeAShownWindowAndKeepTheOtherDimension()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
            ApplicationBuilder.UseMxuiApp(() => new OwnerTestApplication())
                .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
                .UseViewHandler(() => new ViewHandlerProvider()).Build();
            using var window = new Window { Width = 420, Height = 300 };
            var native = (Gtk.Window)window.Handler!.PlatformView!.View!;
            Gdk.FrameClock? clock = null;
            var painted = false;
            var needsActivationConfigure = OperatingSystem.IsLinux() &&
                native.GetDisplay().GetName().StartsWith("wayland", StringComparison.Ordinal);
            GObject.SignalHandler<Gdk.FrameClock> afterPaint = (_, _) =>
                painted = !needsActivationConfigure || native.IsActive;
            GObject.SignalHandler<Gtk.Widget> realized = (_, _) =>
            {
                clock = native.GetFrameClock();
                if (clock is not null) clock.OnAfterPaint += afterPaint;
            };
            native.OnRealize += realized;
            try
            {
                window.Show();
                // Wayland may still configure the opening size when the compositor first activates
                // the window. Exercise the resize only after that configure has been painted.
                Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => painted && native.GetMapped() && native.GetWidth() > 0),
                    $"The warm window must complete its opening paint. Active={native.IsActive}, size={native.GetWidth()}x{native.GetHeight()}.");
                var initialWidth = native.GetWidth();
                var initialHeight = native.GetHeight();

                window.Height = 380;
                Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => native.GetHeight() >= initialHeight + 60),
                    $"A shown GTK4 window must follow Height; height {initialHeight}px -> {native.GetHeight()}px.");
                Assert.AreEqual(initialWidth, native.GetWidth(), "Changing Height keeps the current width.");
                var resizedHeight = native.GetHeight();

                window.Width = 500;
                Assert.IsTrue(Gtk4TestFrames.WaitUntil(() => native.GetWidth() >= initialWidth + 60),
                    $"A shown GTK4 window must follow Width; width {native.GetWidth()}px.");
                Assert.AreEqual(resizedHeight, native.GetHeight(), "Changing Width keeps the current height.");
            }
            finally
            {
                native.OnRealize -= realized;
                if (clock is not null) clock.OnAfterPaint -= afterPaint;
                window.Close();
            }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }

    private sealed class OwnerTestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
