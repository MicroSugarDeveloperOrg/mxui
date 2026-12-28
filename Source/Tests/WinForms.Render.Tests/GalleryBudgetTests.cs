using System.Diagnostics;
using System.Text.Json;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.WinForms;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [PerformanceBudget, TestMethod, Timeout(60000)] public void OrdinaryGalleryBudgetGdi() => MeasureOrdinaryGalleryBudget(false);
#if MXUI_TEST_SKIA
    [PerformanceBudget, TestMethod, Timeout(60000)] public void OrdinaryGalleryBudgetSkia() => MeasureOrdinaryGalleryBudget(true);
#endif
    private sealed record GalleryMeasurement(string Stage, double Milliseconds, long AllocatedBytes);
    private void MeasureOrdinaryGalleryBudget(bool skia)
    {
        var saved = MxuiApplication.SharedApplication; var results = new List<GalleryMeasurement>();
        void Measure(string stage, Action work)
        {
            var allocated = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew(); work(); watch.Stop();
            results.Add(new(stage, watch.Elapsed.TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated));
        }
        try
        {
            var app = new GallerySampleApp(); ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var frame = new InputRasterFixture(skia); frame.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(frame.Scene); var model = new GalleryWindowViewModel(); GalleryShell shell = null!;
            Measure("shell-first-frame", () => { shell = new GalleryShell(); shell.Attach(model); frame.Scene.Content = shell; frame.Paint(); });
            var menu = SelectWalk(shell).OfType<DrawingMenu>().Single(item => item.Mode == DrawingMenuMode.Inline);
            var overview = menu.Items.OfType<DrawingMenuItem>().Single(item => Equals(item.Key, "overview"));
            for (var i = 0; i < 3; i++)
            {
                model.SelectedKey = "button"; frame.Paint();
                Measure("overview-warm", () => { frame.Click(overview); frame.Paint(); }); Assert.AreEqual("overview", model.SelectedKey);
            }
            SelectWalk(shell).OfType<DrawingTextBox>().Single(item => item.Placeholder == "搜索组件").Focus();
            foreach (var c in "Menu") Measure("search-" + c, () => { frame.Scene.OnTextInput(new TextInputEventArgs(c.ToString())); frame.Paint(); });
            Assert.AreEqual("Menu", model.SearchText); model.SearchText = "";
            foreach (var key in new[] { "calendar", "pagination", "combo-box" }) Measure("page-" + key, () => { model.SelectedKey = key; frame.Paint(); });
            var combo = SelectWalk(shell).OfType<DrawingComboBox>().First();
            Measure("popup-first", () => { frame.Click(combo); frame.Paint(); }); Assert.IsTrue(combo.IsDropDownOpen);
            combo.IsDropDownOpen = false; frame.Paint(); Measure("popup-warm", () => { frame.Click(combo); frame.Paint(); }); Assert.IsTrue(combo.IsDropDownOpen);
            // Broad regression guards; responsiveness targets are reported separately
            // by the repeatable script, rather than treating one noisy sample as a percentile.
            foreach (var result in results)
            { Assert.IsLessThan(10000d, result.Milliseconds, result.Stage); Assert.IsLessThan(300L * 1024 * 1024, result.AllocatedBytes, result.Stage); }
        }
        finally
        {
            Console.WriteLine("MXUI_GALLERY_MEASURE " + JsonSerializer.Serialize(new { Backend = skia ? "Skia" : "GDI", Viewport = "1100x1400 DIP @125%", Measurements = results }));
            MxuiApplication.SharedApplication = saved;
        }
    }
}
