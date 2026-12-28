#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
#else
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
#endif
using System.Runtime.InteropServices;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class GtkLabelHeightTests
{
#if MXUI_TEST_GTK4
    const string GtkLibrary = "libgtk-4.so.1";
#else
    const string GtkLibrary = "libgtk-3.so.0";
#endif
    [DllImport(GtkLibrary)] static extern nint gtk_label_get_layout(nint label);
    [DllImport("libpango-1.0.so.0")] static extern void pango_layout_get_pixel_size(nint layout, out int width, out int height);
    [DllImport("libpango-1.0.so.0")] static extern int pango_version();

    [TestMethod, TestCategory("GtkDisplay")]
    public void NativeLabelAndMeasurementUseTheSameLineHeight()
    {
        if (!OperatingSystem.IsLinux() || (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))))
            Assert.Inconclusive("Requires Linux GTK and a display.");
        var previous = MxuiApplication.SharedApplication;
        try
        {
#if MXUI_TEST_GTK4
            Gtk.Module.Initialize();
            if (!Gtk.Functions.InitCheck()) Assert.Inconclusive("No GTK4 display.");
            ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK4().Build();
#else
            Gtk.Application.Init();
            ApplicationBuilder.UseMxuiApp<RenderSampleApp>().UseRender().UseGTK().Build();
#endif
            using var text = new TextBlock { Text = "One\nTwo\nThree" };
            var label = ((TextBlockHandler)text.Handler!).PlatformView!.View!;
#if MXUI_TEST_GTK4
            var handle = label.Handle.DangerousGetHandle();
#else
            var handle = label.Handle;
#endif
            int Height()
            {
                pango_layout_get_pixel_size(gtk_label_get_layout(handle), out _, out var height);
                return height;
            }
            var natural = Height();
            foreach (double? value in new double?[] { 40, 32, null })
            {
                text.LineHeight = value;
                var measured = new TextMeasurer().Measure(new TextLayoutRequest(text.Text!, text.TextStyle, lineHeight: value));
                var actual = Height();
                Console.WriteLine($"Pango {pango_version()} requested={value} natural={natural} measured={measured.Height} label={actual}");
                Assert.AreEqual(value.HasValue && pango_version() >= 15000 ? 3 * value.Value : natural, (double)actual);
                if (value.HasValue && pango_version() >= 15000) Assert.AreEqual(measured.Height, (double)actual);
            }
        }
        finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
    }
}
