using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.GTK4;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class Gtk4WindowInputRegionTests
{
    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeRegionsCanBeReplacedClearedAndResetBeforeWindowDestruction()
    {
        Gtk.Module.Initialize();
        if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("A GTK4 display is required.");
        using var window = Gtk.Window.New();
        try
        {
            window.SetDefaultSize(360, 300); window.Present();
            for (var i = 0; i < 50 && GLib.MainContext.Default().Pending(); i++) GLib.MainContext.Default().Iteration(false);
            var surface = window.GetSurface(); Assert.IsNotNull(surface);
            var input = new WindowInputRegion(new WindowShapeEllipse(new Point(.5, .5), .45, .45));
            var client = new Rect(0, 0, 360, 300);
            for (var i = 0; i < 50; i++)
            {
                Gtk4InputRegion.Apply(surface, input, false, client, false);
                Gtk4InputRegion.Apply(surface, input, true, client, false);
                Gtk4InputRegion.Apply(surface, new WindowInputRegion(), false, client, false);
                Gtk4InputRegion.Apply(surface, null, false, client, false);
            }
        }
        finally { window.Destroy(); }
    }
}
