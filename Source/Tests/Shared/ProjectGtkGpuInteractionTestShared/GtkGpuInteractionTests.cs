#if MXUI_TEST_GTK4
using MicroSugar.Mxui.GTK4;
using MicroSugar.Mxui.GTK4.Rendering;
using MicroSugar.Mxui.GTK4.Rendering.OpenGL;
using SoftwareHost = MicroSugar.Mxui.GTK4.Rendering.Gtk4RenderSurfaceHost;
#else
using MicroSugar.Mxui.GTK;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.GTK.Rendering.OpenGL;
using SoftwareHost = MicroSugar.Mxui.GTK.Rendering.GtkRenderSurfaceHost;
#endif
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Hosting;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;

namespace MicroSugar.Mxui.ContractTests;
#if !MXUI_TEST_GTK4

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

[TestClass, DoNotParallelize]
public partial class GtkGpuInteractionTests
{
    [TestMethod]
    [DataRow(TextLayoutAlignment.Start)]
    [DataRow(TextLayoutAlignment.Center)]
    [DataRow(TextLayoutAlignment.End)]
    public void PangoFractionalWidthReportsActualLineOverflow(TextLayoutAlignment alignment)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 500, 200);
        using var native = new Cairo.Context(target);
#if MXUI_TEST_GTK4
        using var session = new Gtk4DrawingSession(native,
#else
        using var session = new GtkDrawingSession(native,
#endif
            new RenderSurfaceInfo(new Size(500, 200), 500, 200, 1, 1, 1), () => { });
        var context = (ITextLayoutContext)session.Context;
        foreach (var direction in new[] { TextLayoutDirection.Auto, TextLayoutDirection.LeftToRight, TextLayoutDirection.RightToLeft })
            foreach (var fraction in new[] { 0d, 1d / 7, 1d / 3, .0007, .9999 })
            {
                using var layout = context.CreateTextLayout(new TextLayoutRequest("09:30\nمرحبا",
                    new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: 14), new Size(200 + fraction, 100),
                    TextLayoutWrapping.Wrap, alignment, direction: direction));
                var metrics = layout.Metrics;
                var outside = metrics.Lines.Any(line => line.Left < 0 || line.Left + line.Width > metrics.Size.Width ||
                    line.Top + line.Height > metrics.Size.Height);
                Assert.IsTrue(!outside || metrics.HasOverflow, $"{direction}/{alignment}/{fraction}: native line overflow must be reported.");
                context.DrawTextLayout(layout, Point.Zero, MicroSugar.Mxui.Media.Colors.Black);
            }
    }

    [TestMethod]
    public void PangoEditorMovesThroughMixedVisualRunsAndCollapsesRtlSelection()
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 600, 120);
        using var native = new Cairo.Context(target);
#if MXUI_TEST_GTK4
        using var session = new Gtk4DrawingSession(native,
#else
        using var session = new GtkDrawingSession(native,
#endif
            new RenderSurfaceInfo(new Size(600, 120), 600, 120, 1, 1), () => { });
        using var scene = new DrawingScene();
        using var styles = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        using var box = new DrawingTextBox { Text = "abc אבג xyz",
            TextStyle = new MicroSugar.Mxui.Typography.FontDescriptor("Arial", 24) };
        scene.Children.Add(box); scene.Arrange(new Rect(0, 0, 600, 60)); box.Arrange(new Rect(0, 0, 600, 60)); scene.OnGotFocus(EventArgs.Empty);
        box.Selection = new TextSelection(0, 0); Paint();
        var previous = box.CaretBounds!.Value.X;
        var reversed = false;
        for (var i = 0; i < 10; i++)
        {
            var offset = box.CaretPosition.TextPosition;
            scene.OnKeyDown(new KeyEventArgs(Key.Right)); Paint();
            Assert.IsTrue(box.CaretBounds!.Value.X > previous);
            reversed |= box.CaretPosition.TextPosition < offset;
            previous = box.CaretBounds.Value.X;
        }
        Assert.IsTrue(reversed);
        box.Text = "אבגד"; box.Selection = new TextSelection(0, 0); Paint();
        scene.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.Shift));
        scene.OnKeyDown(new KeyEventArgs(Key.Left, ModifierKeys.Shift));
        Assert.AreEqual(new TextSelection(0, 2), box.Selection);
        scene.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(0, box.CaretPosition.TextPosition);
        void Paint() => PaintElement(box);
        void PaintElement(IDrawingElement element)
        {
            element.Draw(session.Context);
            if (element is IDrawingContainer container)
                foreach (var child in container.Children) PaintElement(child);
        }
    }

    [TestMethod, DataRow(true), DataRow(false), TestCategory("GtkDisplay")]
    public void SizeToContentFitsTheFirstCairoFrame(bool sizeModeFirst)
    {
        if (!OperatingSystem.IsLinux()) Assert.Inconclusive("Linux GTK provides Pango startup measurement.");
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        IRenderSurfaceHost? host = null;
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseTestRenderHost(() => host = new SoftwareHost())
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        const string text = "First visible size from native Pango";
        const int fontSize = 16;
        using var label = new DrawingTextBlock
        {
            Text = text,
            FontSize = fontSize,
            Theme = null,
            Foreground = MicroSugar.Mxui.Media.Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        using var stack = new DrawingStack();
        stack.Children.Add(label);
        using var scene = new DrawingScene(null) { Content = stack };
        using var content = new DrawingContentView(scene);
        using var window = new Window { Width = 640, Height = 360, Padding = new Thickness(24) };
        if (sizeModeFirst) window.SizeToContent = SizeToContent.WidthAndHeight;
        window.Content = content;
        if (!sizeModeFirst) window.SizeToContent = SizeToContent.WidthAndHeight;
        Size? firstFrame = null;
        EventHandler onFrame = (_, _) => firstFrame ??= host!.Surface.Info.LogicalSize;
        host!.Frame += onFrame;
        try
        {
            window.Show();
            var wait = Stopwatch.StartNew();
            while (firstFrame is null && content.LastRenderError is null && wait.Elapsed.TotalSeconds < 8)
            {
                Pump();
                Thread.Sleep(2);
            }
            Assert.IsNull(content.LastRenderError);
            Assert.IsNotNull(firstFrame, "The content-sized window must present a frame.");
            var feature = host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>();
            Assert.IsNotNull(feature);
            using var layout = feature.CreateTextLayout(new TextLayoutRequest(text,
                new MicroSugar.Mxui.Typography.FontDescriptor(fontSize: fontSize)));
            Assert.IsNotNull(layout);
            Assert.AreEqual(Math.Ceiling(layout.Metrics.Size.Width), firstFrame.Value.Width, 1);
            Assert.AreEqual(Math.Ceiling(layout.Metrics.Size.Height), firstFrame.Value.Height, 1);
            Assert.AreEqual(SizeToContent.WidthAndHeight, window.SizeToContent);
            TestContext.WriteLine($"First viewport {firstFrame} at scale {host.Surface.Info.ScaleX}, mode first={sizeModeFirst}");
        }
        finally
        {
            host.Frame -= onFrame;
            try { window.Close(); Settle(); }
            finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
        }
    }

    [TestMethod, TestCategory("GtkDisplay")]
    public void SizeToContentFollowsWarmNativeTextBeforeTheNextDraw()
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        IRenderSurfaceHost? host = null;
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseTestRenderHost(() => host = new SoftwareHost())
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var label = new DrawingTextBlock
        {
            Text = "Initial sample with enough room",
            Theme = null,
            Foreground = MicroSugar.Mxui.Media.Brushes.Black,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        using var stack = new DrawingStack();
        stack.Children.Add(label);
        using var scene = new DrawingScene(null) { Content = stack };
        using var content = new DrawingContentView(scene);
        using var shell = new Window { Content = content, Width = 500, Height = 220 };
        var native = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        var frames = 0;
        host!.Frame += (_, _) => frames++;
        try
        {
            shell.Show();
            Settle();
            Assert.IsGreaterThan(0, frames);
            content.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var initial = content.DesiredSize.Width;
            var first = host.Surface.Info.LogicalSize.Width;
            var lastFrame = frames;
            label.Text = "Substantially wider native Pango shaping in the same GTK frame";
            content.Measure(double.PositiveInfinity, double.PositiveInfinity);
            var expanded = content.DesiredSize.Width;
            Assert.AreEqual(lastFrame, frames);
            TestContext.WriteLine($"synchronous width {initial:F3}->{expanded:F3}; glyph feature available={host.Surface.GetFeature<IRenderSurfaceTextLayoutFeature>() is not null}");
            Assert.IsGreaterThan(initial + 40, expanded);

            shell.SizeToContent = SizeToContent.WidthAndHeight;
            shell.Measure(shell.Width, shell.Height);
            Settle();
            var second = host.Surface.Info.LogicalSize.Width;
            TestContext.WriteLine($"label width {initial:F3}->{expanded:F3}; window width {first:F3}->{second:F3}; scale={host.Surface.Info.ScaleX:F3}");
            Assert.AreEqual(SizeToContent.WidthAndHeight, shell.SizeToContent);
            Assert.AreEqual(expanded, second, 2);

            lastFrame = frames;
            label.Text = "Short";
            scene.UpdateLayout();
            content.Measure(double.PositiveInfinity, double.PositiveInfinity);
            Assert.AreEqual(lastFrame, frames);
            Assert.IsLessThan(initial, content.DesiredSize.Width);
            shell.Measure(shell.Width, shell.Height);
            Settle();
            var third = host.Surface.Info.LogicalSize.Width;
            TestContext.WriteLine($"label width shrunk to {label.DesiredSize.Width:F3}; window width to {third:F3}");
            Assert.IsLessThan(second - 40, third);
        }
        finally
        {
            HideWindow(native);
            native.Destroy();
            typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous);
        }
    }

    [TestMethod, DataRow(false), DataRow(true), TestCategory("GtkDisplay")]
    public void SoftwareTimelineAndBadgeNavigationKeepsTheNativeHostRendering(bool maximized)
    {
        InitializeToolkit();
        var previous = MxuiApplication.SharedApplication;
        IRenderSurfaceHost? host = null; Exception? failure = null;
        ApplicationBuilder.UseMxuiApp(() => new RenderSampleApp())
            .Use(() => new ApplicationLifeCycle()).UseDispatcher<MxuiDispatcher>()
            .UseTestRenderHost(() => host = new SoftwareHost())
            .UseViewHandler(() => new ViewHandlerProvider()).Build();
        using var shell = new RenderSampleGalleryWindow(failure: error => failure = error)
            { StartPosition = StartPosition.Manual, X = 80, Y = 100 };
        var window = (Gtk.Window)shell.Handler!.PlatformView!.View!;
        var frames = 0; host!.Frame += (_, _) => frames++;
        try
        {
            ShowWindow(window); Settle();
            if (maximized) { window.Maximize(); Settle(); }
            foreach (var index in new[] { 1, 57, 1, 52, 1 })
            {
                var before = frames; var watch = Stopwatch.StartNew();
                ClickNavigation(shell, index); Settle();
                Assert.IsNull(failure, failure?.ToString());
                Assert.IsTrue(frames > before, "The native software host must keep presenting after navigation.");
                TestContext.WriteLine($"Native software gallery {index}: frames={frames - before}, elapsed={watch.Elapsed.TotalMilliseconds:F2}ms; size={host.Surface.Info.LogicalSize}.");
            }
        }
        finally
        {
            HideWindow(window);
            try { window.Destroy(); }
            finally { typeof(MxuiApplication).GetProperty(nameof(MxuiApplication.SharedApplication))!.SetValue(null, previous); }
        }
    }

}
