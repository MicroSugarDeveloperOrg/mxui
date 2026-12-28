using MicroSugar.Mxui.GTK4.Rendering;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
[DoNotParallelize]
public sealed class Gtk4AnnouncementTests
{
    [TestMethod]
    public void MissingAndTestContextsDoNotEstablishAnnouncementSupport()
    {
        Assert.IsFalse(Gtk4RenderSurfaceHost.CanAnnounceWidget(0));
        Assert.IsFalse(Gtk4RenderSurfaceHost.CanAnnounceContext(null));
        Assert.IsFalse(Gtk4RenderSurfaceHost.CanAnnounceContext("GtkTestATContext"));
        Assert.IsTrue(Gtk4RenderSurfaceHost.CanAnnounceContext("GtkAtSpiContext"));
        Assert.IsTrue(Gtk4RenderSurfaceHost.CanAnnounceContext("GtkAccessKitContext"));
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void RealizedHostAnnouncementsDoNotInvokeAnUnsupportedNativeBackend()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK display is required.");
        if (Gtk.Functions.GetMinorVersion() < 14) Assert.Inconclusive("GTK 4.14 is required for announcements.");
        using var window = Gtk.Window.New();
        using var host = new Gtk4RenderSurfaceHost();
        var outer = (Gtk.Overlay)host.PlatformView.View!;
        var area = (Gtk.DrawingArea)outer.GetChild()!;
        window.SetDefaultSize(240, 120); window.SetChild(outer); window.Present();
        try
        {
            Assert.IsTrue(host.IsAvailable, "The regression requires a realized host, not an unmapped widget.");
            var focused = area.HasFocus;
            // This used to terminate the process with 0xC0000005 on the Windows
            // GtkTestATContext. Real AT-SPI/AccessKit contexts still use GTK announce.
            host.Announce("拼音 n：候选 你、呢 😀");
            host.Announce("已提交：你");
            Assert.IsTrue(host.IsAvailable);
            Assert.AreEqual(focused, area.HasFocus);
            host.Dispose();
            host.Announce("A retired host must not call native code.");
        }
        finally { host.Dispose(); window.Destroy(); }
    }
}
