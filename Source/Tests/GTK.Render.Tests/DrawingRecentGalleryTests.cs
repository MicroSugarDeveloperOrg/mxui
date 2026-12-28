using System.Diagnostics;
using System.Runtime.InteropServices;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Input;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

[TestClass]
public class DrawingRecentGalleryTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [DataRow(true), DataRow(false)]
    public void StartupHoverDoesNotBecomeKeyboardFocusAfterMaximize(bool hoverBeforeActivation)
    {
        var normal = new RenderSurfaceInfo(new Size(1100, 1400), 1100, 1400, 1, 1);
        var maximized = new RenderSurfaceInfo(new Size(1920, 1400), 1920, 1400, 1, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, 1920, 1400);
        using var native = new Cairo.Context(pixels);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(0, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var surface = new Surface(native, normal);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(normal); scene.OnLoaded();
        try
        {
            viewport.Arrange(new Rect(normal.LogicalSize));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            var button = FindButton(page, "通用 / Button 按钮")!;
            var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
            if (!hoverBeforeActivation) scene.OnGotFocus(EventArgs.Empty);
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse)
                { X = bounds.X + 10, Y = bounds.Y + 10 });
            scene.OnPointerExited(new(PointerPhase.Exited, PointerDeviceType.Mouse)); // Pointer moved to title-bar maximize.
            surface.Info = maximized; renderer.Resize(maximized);
            viewport.Arrange(new Rect(maximized.LogicalSize));
            scene.OnGotFocus(EventArgs.Empty);
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.FromMilliseconds(300)));
            Assert.AreSame(button, scene.FocusedElement);
            Assert.IsFalse(DrawingFocus.IsFocusVisible(button));
            Assert.AreEqual(0d, button.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").Opacity, "The theme hides the focus adorner through Opacity.");
            Assert.IsFalse(button.StyleStates.Contains("pointerover"));
            bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
            scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
                { X = bounds.X + 10, Y = bounds.Y + 10, PointerId = 0, Button = MouseButton.Left });
            scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
                { X = bounds.X + 10, Y = bounds.Y + 10, PointerId = 0, Button = MouseButton.Left });
            scene.OnKeyUp(new(Key.Tab)); // An isolated release does not establish keyboard navigation.
            foreach (var key in new[] { Key.A, Key.D1, Key.Backspace, Key.Delete, Key.LeftShift, Key.ControlKey, Key.Escape, Key.F5, Key.ImeProcessed })
            {
                scene.OnKeyDown(new(key)); scene.OnKeyUp(new(key));
                Assert.AreSame(button, scene.FocusedElement);
                Assert.IsFalse(DrawingFocus.IsFocusVisible(button), $"{key} must not turn pointer focus into a keyboard outline.");
            }
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.FromMilliseconds(300)));
            Assert.AreEqual(0d, button.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").Opacity, "The theme hides the focus adorner through Opacity.");
            scene.OnKeyDown(new(Key.Tab));
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.FromMilliseconds(300)));
            var next = (DrawingButton)scene.FocusedElement!;
            Assert.AreNotSame(button, next);
            Assert.IsGreaterThan(0d, next.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner").Opacity, "The theme shows the focus adorner through Opacity.");
            scene.OnPointerMoved(new(PointerPhase.Moved, PointerDeviceType.Mouse) { X = 1000, Y = 1000 });
            Assert.IsTrue(DrawingFocus.IsFocusVisible(next), "Mouse movement must not erase a genuine keyboard focus cue.");
            scene.OnKeyDown(new(Key.A)); scene.OnKeyUp(new(Key.A));
            Assert.IsTrue(DrawingFocus.IsFocusVisible(next), "Typing must preserve an existing keyboard cue.");
            scene.OnLostFocus(EventArgs.Empty); scene.OnGotFocus(EventArgs.Empty);
            Assert.AreSame(next, scene.FocusedElement);
            Assert.IsTrue(DrawingFocus.IsFocusVisible(next));
        }
        finally { renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }

    [TestMethod]
    [DataRow(1), DataRow(2)]
    public void SegmentedGalleryStaysPixelStableAcrossSelectionAndCompactingCollection(int scale)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels); native.Scale(scale, scale);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(54, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize));
            var frame = 0;
            void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
            for (var i = 0; i < 4; i++) Paint();
            var controls = Descendants(page).OfType<DrawingSegmented>().ToArray();
            Assert.IsTrue(controls.Length >= 8);
            for (var cycle = 0; cycle < 12; cycle++)
            {
                foreach (var control in controls.Where(control => control.IsEnabled))
                    control.SelectedIndex = cycle % control.ItemsSource!.Cast<object>().Count();
                for (var i = 0; i < 5; i++)
                {
                    Paint();
                    if (i == 1) { GC.Collect(2, GCCollectionMode.Forced, true, true); GC.WaitForPendingFinalizers(); }
                }
                pixels.Flush(); var expected = pixels.Data;
                GC.Collect(2, GCCollectionMode.Forced, true, true); GC.WaitForPendingFinalizers();
                Paint(); pixels.Flush();
                CollectionAssert.AreEqual(expected, pixels.Data, "Settled selection must not turn into random pixels after compaction.");
            }
            var watch = Stopwatch.StartNew();
            for (var i = 0; i < 30; i++) Paint();
            TestContext.WriteLine($"Segmented complete gallery Cairo, 1100x1400 scale={scale}: {watch.Elapsed.TotalMilliseconds / 30:F2}ms/frame; 12 selection cycles with compacting GC passed. Offscreen, not native presentation latency.");
        }
        finally { renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }

    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var descendant in Descendants(child)) yield return descendant;
    }

    [TestMethod]
    [DataRow(0, "通用 / Button 按钮", 1), DataRow(0, "通用 / Button 按钮", 2)]
    [DataRow(37, "Item 1", 1), DataRow(37, "Item 1", 2)]
    [DataRow(37, "Item 20000", 1)]
    [DataRow(37, "Scrollable button 1", 1)]
    [DataRow(46, "Cell 0", 1), DataRow(46, "Cell 0", 2)]
    [DataRow(46, "Cell 50500", 1)]
    [DataRow(46, "Inner row 0", 1)]
    [DataRow(59, "查看", 1), DataRow(59, "查看", 2)]
    public void GalleryItemsReserveSpaceForAllFourFocusOutlineEdges(int category, string caption, int scale)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels);
        native.Scale(scale, scale);
        // Use the actual application's theme/resource scopes, including data-template slots.
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(category, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info);
        scene.OnLoaded();
        try
        {
            for (var frame = 1; frame <= 3; frame++)
            { viewport.Arrange(new Rect(info.LogicalSize)); renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(16))); }
            scene.OnGotFocus(EventArgs.Empty);
            var navigate = caption == "Item 20000" ? "虚拟列表定位末项 / 回到起点" :
                caption == "Cell 50500" ? "跳到远端单元格 50500" : null;
            if (navigate is not null)
            {
                FindButton(page, navigate)!.OnClick();
                for (var frame = 1; frame <= 3; frame++)
                    renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            }
            var button = FindButton(page, caption);
            Assert.IsNotNull(button, $"The actual sample must realize '{caption}'.");
            Assert.IsTrue(button.Focus());
            renderer.Render(new(4, TimeSpan.Zero, TimeSpan.FromMilliseconds(200)));
            Assert.AreSame(button, scene.FocusedElement);
            DrawingScrollViewer? scroll = null;
            for (var ancestor = button.VisualParent; ancestor is not null; ancestor = ancestor.VisualParent)
            {
                if (ancestor is DrawingScrollViewer viewer) scroll ??= viewer;
                if (ancestor is DrawingVirtualizingItemsControl or DrawingSpatialItemsControl)
                {
                    var items = (DrawingItemsControl)ancestor;
                    Assert.IsTrue(items.ItemContainers.Count < 200, "Reserving ink must retain viewport-bounded realization.");
                    TestContext.WriteLine($"'{caption}' live containers={items.ItemContainers.Count}.");
                }
            }
            var part = button.TemplateNameScope!.Get<DrawingFocusAdorner>("PART_FocusAdorner");
            Assert.IsTrue(part.IsVisible);
            var bounds = DrawingSemanticTree.GetBounds(scene, button)!.Value;
            var color = ((SolidColorBrush)part.BorderBrush!).Color;
            var expected = unchecked((int)((uint)color.A << 24 | (uint)color.R << 16 | (uint)color.G << 8 | color.B));
            pixels.Flush();
            var focusPoints = new List<Point> {
                new Point(bounds.Left - 3, bounds.Top + bounds.Height / 2),
                new Point(bounds.Left + bounds.Width / 2, bounds.Top - 3),
                new Point(bounds.Left + bounds.Width / 2, bounds.Bottom + 3) };
            if (scroll is null || button.LayoutRect.Width <= scroll.ViewportWidth)
                focusPoints.Add(new Point(bounds.Right + 3, bounds.Top + bounds.Height / 2));
            else
            {
                // Accessibility bounds stop at the viewport edge. An oversized
                // button keeps its leading outline visible; its far edge is offscreen.
                Assert.IsTrue(bounds.Width < button.LayoutRect.Width);
                TestContext.WriteLine($"'{caption}' is {button.LayoutRect.Width:F1} DIP wide in a {scroll.ViewportWidth:F1} DIP viewport.");
            }
            foreach (var point in focusPoints)
            {
                // Never read outside the native image: an unexpected layout must fail this test, not the test host.
                Assert.IsTrue(point.X >= 0 && point.Y >= 0 && point.X * scale < info.PixelWidth && point.Y * scale < info.PixelHeight,
                    $"Focus outline sample {point} of '{caption}' bounds {bounds} lies outside the {info.LogicalSize} surface.");
                var offset = (int)(point.Y * scale) * pixels.Stride + (int)(point.X * scale) * 4;
                Assert.AreEqual(expected, Marshal.ReadInt32(pixels.DataPtr, offset), $"Clipped focus outline at {point}, scale={scale}.");
            }
            var watch = Stopwatch.StartNew();
            for (var frame = 5; frame < 35; frame++)
                renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
            TestContext.WriteLine($"Gallery {category} '{caption}', retained Cairo drawing, 1100x1400, scale={scale}: {watch.Elapsed.TotalMilliseconds / 30:F2}ms/frame; offscreen, not native input/presentation latency.");
            scene.OnLostFocus(EventArgs.Empty);
            renderer.Render(new(35, TimeSpan.Zero, TimeSpan.FromMilliseconds(200)));
            pixels.Flush();
            foreach (var point in focusPoints)
            {
                var offset = (int)(point.Y * scale) * pixels.Stride + (int)(point.X * scale) * 4;
                Assert.AreNotEqual(expected, Marshal.ReadInt32(pixels.DataPtr, offset), "Retired focus ink must be repainted.");
            }
            if (category == 0)
            {
                var layout = button.LayoutRect; var desired = button.DesiredSize;
                // The theme shows the adorner through Opacity (:focus-visible); a local value overrides it.
                part.IsVisible = true; part.Opacity = 1; part.BorderBrush = Brushes.Gold; part.BorderThickness = 3; part.Offset = 1; part.CornerRadius = CornerRadius.Zero;
                renderer.Render(new(36, TimeSpan.Zero, TimeSpan.FromMilliseconds(200)));
                Assert.AreEqual(layout, button.LayoutRect); Assert.AreEqual(desired, button.DesiredSize);
                Assert.IsFalse(part.IsHitTestVisible); Assert.IsFalse(part.Focusable);
                pixels.Flush();
                var pixel = Marshal.ReadInt32(pixels.DataPtr, (int)((bounds.Top + bounds.Height / 2) * scale) * pixels.Stride + (int)((bounds.Left - 3) * scale) * 4);
                Assert.AreEqual(unchecked((int)0xffffd700), pixel, "The independent adorner must honor overridden brush, width and gap.");
                var clicks = 0; button.Click += (_, _) => clicks++;
                scene.OnGotFocus(EventArgs.Empty);
                scene.OnPointerPressed(new(PointerPhase.Pressed, PointerDeviceType.Mouse)
                    { X = bounds.X + 10, Y = bounds.Y + 10, PointerId = 0, Button = MouseButton.Left });
                scene.OnPointerReleased(new(PointerPhase.Released, PointerDeviceType.Mouse)
                    { X = bounds.X + 10, Y = bounds.Y + 10, PointerId = 0, Button = MouseButton.Left });
                Assert.AreEqual(1, clicks, "A visible focus adorner must not intercept button input.");
            }
        }
        finally
        {
            renderer.Detach();
            page.Dispose(); viewport.Content = null;
        }
    }

    private static DrawingButton? FindButton(IDrawingElement element, string caption)
    {
        if (element is DrawingButton button && Equals(button.Content, caption) && button.LayoutRect.Width > 0 && button.LayoutRect.Height > 0) return button;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                if (FindButton(child, caption) is { } found) return found;
        return null;
    }

    [TestMethod]
    [DataRow(57, 1)]
    [DataRow(57, 2)]
    [DataRow(52, 1)]
    public void BatchedGalleryPagesPaintAndLeaveTheCairoSurfaceUsable(int category, int scale)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels);
        native.Scale(scale, scale);
        using var scene = new DrawingScene();
        using var theme = AntDesignStyles.Attach(scene);
        using var viewport = new DrawingScrollViewer();
        scene.Children.Add(viewport);
        var surface = new Surface(native, info);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(info);
        scene.OnLoaded();
        var frame = 0;
        var watch = Stopwatch.StartNew();
        try
        {
            for (var round = 0; round < 2; round++)
            {
                foreach (var index in new[] { 0, category, 1 })
                {
                    using var page = new RenderSampleGalleryPage(index, _ => { });
                    page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
                    try
                    {
                        using (DrawingStyles.BeginUpdate()) viewport.Content = page;
                        for (var paint = 0; paint < 3; paint++)
                        {
                            viewport.Arrange(new Rect(info.LogicalSize));
                            renderer.Render(new(++frame, TimeSpan.Zero, TimeSpan.FromMilliseconds(16)));
                        }
                        Assert.IsTrue(page.LayoutRect.Width > 0 && page.LayoutRect.Height > 0);
                        Assert.IsTrue(scene.HitTest(new Point(100, 100)) is not null);
                    }
                    finally
                    {
                        using var styles = DrawingStyles.BeginUpdate();
                        try { page.Dispose(); }
                        finally { viewport.Content = null; }
                    }
                }
            }
            Assert.AreEqual(Cairo.Status.Success, native.Status);
            TestContext.WriteLine($"Cairo gallery category={category}, viewport=1100x1400, scale={scale}, 6 attachments/18 frames={watch.Elapsed.TotalMilliseconds:F2}ms. Offscreen, not native presentation latency.");
        }
        finally { renderer.Detach(); }
    }

    private sealed class Surface(Cairo.Context native, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layouts = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; set; } = info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new GtkDrawingSession(native, Info, _layouts, () => { });
    }
}
