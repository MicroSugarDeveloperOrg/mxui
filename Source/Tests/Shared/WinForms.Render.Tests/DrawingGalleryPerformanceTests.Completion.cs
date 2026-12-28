using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Real GDI+/Skia offscreen frame timings, not visible-window or device latency.</summary>
public partial class DrawingGalleryPerformanceTests
{
    private void RenderCompletionPage(int category, bool skia, RenderSampleGalleryPage page)
    {
        using var bitmap = new Bitmap(700, 760); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        page.Height = category == 35 ? 1000 : 760;
        using var viewport = new DrawingScrollViewer { Content = page }; scene.Children.Add(viewport);
        scene.SizeChanged += (_, _) => viewport.Arrange(new Rect(0, 0, 700, 760));
        var example = ((DrawingStack)page.Examples.Child!).Children[0];
        if (example is RenderSampleSwitch switchSample)
        {
            // The two loading demonstrations intentionally spin forever. Stop them for the idle-frame check without disabling transitions.
            switchSample.Model.ToggleLoading.Execute(null);
            var controls = DrawingTree.GetNameScope(switchSample)!.Get<DrawingStack>("ControlLayout");
            controls.Children.OfType<DrawingSwitch>().Single(control => control.StyleClasses.Contains("small") && control.IsLoading).IsLoading = false;
        }
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 760), 700, 760, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info); renderer.Attach(surface); renderer.Resize(info);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++; var frame = 0;
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle()
        {
            for (var pass = 0; pass < 6; pass++) Paint();
            var settled = invalidations; Paint(); Paint();
            Assert.AreEqual(settled, invalidations, "Stable controls must not leave animation, repeat or layout frame loops.");
        }
        try
        {
            Settle(); var samples = new List<double>(); var watch = new Stopwatch(); var allocated = GC.GetAllocatedBytesForCurrentThread();
            if (example is RenderSampleDataGrid initialGrid) { Assert.IsTrue(initialGrid.Table.RealizedRowCount > 0, "The XAML gallery must actually arrange and display its table."); Assert.IsTrue(initialGrid.Table.RealizedCellCount > 0); }
            for (var i = 0; i < 20; i++)
            {
                watch.Restart();
                switch (example)
                {
                    case RenderSampleSwitch sample: sample.PrimarySwitch.IsChecked = i % 2 == 0; break;
                    case RenderSampleInputPrimitives sample: sample.HorizontalBar.Value = i; break;
                    case RenderSampleNumericInput sample: sample.Amount.Value = i; break;
                    case RenderSampleDateTimeInput sample when category == 32: sample.Calendar.MoveMonth(i % 2 == 0 ? 1 : -1); break;
                    case RenderSampleDateTimeInput sample when category == 33: sample.Date.SelectedDate = new DateTime(2026, 11, 1).AddDays(i); break;
                    case RenderSampleDateTimeInput sample: sample.Time.SelectedTime = TimeSpan.FromMinutes(13 * 60 + i); break;
                    case RenderSampleDataGrid sample: sample.Table.ScrollTo(i % 2 == 0 ? 0 : 2800, i * 720); Assert.IsTrue(sample.Table.RealizedRowCount <= 14); break;
                    default: page.PageStatus.Text = "Layout status " + i; break;
                }
                Settle(); samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (example is RenderSampleDateTimeInput dateTime && category is 33 or 34)
            {
                DrawingPickerBase picker = category == 33 ? dateTime.Date : dateTime.Time;
                var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); Assert.IsNull(popup.Content);
                picker.IsDropDownOpen = true; Settle(); var content = (IDrawingElement)popup.Content!; Assert.IsNotNull(content);
                Assert.AreSame(scene, DrawingTree.GetVisualRoot(popup)); Assert.IsTrue(content.LayoutRect.Width > 0);
                picker.IsDropDownOpen = false; Settle();
                for (var i = 0; i < 3; i++)
                { picker.IsDropDownOpen = true; Settle(); Assert.AreSame(scene, DrawingTree.GetVisualRoot(popup)); picker.IsDropDownOpen = false; Settle(); }
                Assert.AreSame(content, popup.Content, "Opening retains the owned popup body in the existing scene.");
            }
            var nonWhite = 0;
            for (var y = 0; y < bitmap.Height; y += 8) for (var x = 0; x < bitmap.Width; x += 8)
                if (bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.White.ToArgb()) nonWhite++;
            Assert.IsTrue(nonWhite > 30, "Compiled default appearances must produce visible pixels on both backends.");
            samples.Sort(); TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")}, category {category}, single 700x760 surface: " +
                $"20 warm updates including 8 convergence/check frames/update, p50={samples[10]:F3} ms, p95={samples[18]:F3} ms, " +
                $"managed={allocated / 20} bytes/update; nonwhite sampled pixels={nonWhite}. Not device or click-to-present latency.");
        }
        finally { renderer.Detach(); scene.Children.Remove(viewport); viewport.Content = null; page.Dispose(); }
    }
}
