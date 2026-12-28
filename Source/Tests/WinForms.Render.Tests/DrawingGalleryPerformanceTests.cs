using System.Diagnostics;
using System.Drawing;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

/// <summary>Real GDI+/Skia offscreen frame timings, not visible-window or device latency.</summary>
[TestClass]
public partial class DrawingGalleryPerformanceTests
{
    [TestMethod]
    [Timeout(20000)]
    public void EditableComboFirstInputAndDeletionUseTheRealSoftwareTextLayout()
    {
        using var bitmap = new Bitmap(700, 1000); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var sample = new RenderSampleValueControls(0) { Width = 680 };
        scene.Children.Add(sample);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 1000), 700, 1000, 1, 1, 1);
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(graphics, info)); renderer.Resize(info);
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.Zero, TimeSpan.Zero));
        try
        {
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); Paint();
            // Section 0 presents the Ant select gallery (RenderSampleSelects): take its first editable select and auto-complete box.
            static IEnumerable<IDrawingElement> Tree(IDrawingElement root)
            { if (root is IDrawingContainer container) foreach (var child in container.Children) { yield return child; foreach (var nested in Tree(child)) yield return nested; } }
            var rendered = Tree(sample).ToArray();
            var editable = rendered.OfType<DrawingComboBox>().First(box => box.IsEditable && box is not DrawingAutoCompleteBox && box.IsInputEnabled);
            var autoComplete = rendered.OfType<DrawingAutoCompleteBox>().First(box => box.IsInputEnabled);
            foreach (var combo in new DrawingComboBox[] { editable, autoComplete })
            {
                var editor = combo.TemplateNameScope!.Get<DrawingTextBox>("PART_EditableTextBox");
                Assert.IsTrue(editor.Focus());
                var bounds = DrawingSemanticTree.GetBounds(scene, editor)!.Value;
                scene.OnPointerMoved(new(Input.PointerPhase.Moved, Input.PointerDeviceType.Mouse) { X = bounds.X + 12, Y = bounds.Y + 12 });
                foreach (var text in new[] { "a", "北", "😀" })
                {
                    scene.OnTextInput(new(text)); Paint();
                    scene.OnKeyDown(new(Input.Key.Back)); Paint();
                    Assert.AreEqual("", editor.Text); Assert.AreEqual("", combo.Text); Assert.AreSame(editor, scene.FocusedElement);
                    scene.OnTextInput(new(text)); Paint(); editor.Selection = new(0, editor.Text.Length);
                    scene.OnKeyDown(new(Input.Key.Delete)); Paint(); Assert.AreEqual("", editor.Text);
                }
            }
        }
        finally { renderer.Detach(); }
    }
    [TestMethod] [DataRow(SecondEngine.On)] [TestCategory("Performance")]
    public void DrawingScrollViewerBarsRenderLiveStatusWithoutReplacingRetainedButtonTemplates(bool skia)
    {
        using var bitmap = new Bitmap(700, 1100); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        var sample = new RenderSampleScrollViewer { Width = 640, Height = 1000 };
        scene.Children.Add(sample);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 1100), 700, 1100, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info);
        var frame = 0; void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
        try
        {
            scene.OnLoaded(); sample.Arrange(new Rect(0, 0, 640, 1000));
            for (var index = 0; index < 8; index++) Paint();
            var templates = ((DrawingStack)sample.Ordinary.Content!).Children.OfType<DrawingButton>()
                .Select(button => (button, button.TemplateRoot)).ToArray();
            var timings = new List<double>(); var allocations = new List<long>();
            for (var index = 0; index < 30; index++)
            {
                var bytes = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
                sample.VerticalBar.Value = index % 2 == 0 ? 49 : 97;
                Paint(); watch.Stop(); timings.Add(watch.Elapsed.TotalMilliseconds);
                allocations.Add(GC.GetAllocatedBytesForCurrentThread() - bytes);
                Assert.AreEqual(sample.VerticalBar.Value, sample.Ordinary.VerticalOffset);
                StringAssert.Contains(sample.OrdinaryStatus.Text!, $"Y={sample.Ordinary.VerticalOffset:0}");
                foreach (var (button, template) in templates) Assert.AreSame(template, button.TemplateRoot);
            }
            sample.VerticalBar.Value = sample.VerticalBar.Maximum; Paint();
            Assert.AreEqual(sample.Ordinary.ScrollableExtent, sample.Ordinary.VerticalOffset);
            sample.VirtualLast.OnClick(); Paint();
            Assert.IsTrue(sample.Virtual.Items!.ItemContainers.Count < 12);
            Assert.AreEqual(sample.Virtual.ScrollableExtent, sample.Virtual.VerticalOffset);
            timings.Sort(); allocations.Sort();
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} ScrollViewer generated sample, scrollbar+live status+frame p50={timings[15]:F3}ms p95={timings[28]:F3}ms; managed p50={allocations[15]}B. Desktop offscreen, not browser/device latency.");
        }
        finally { renderer.Detach(); scene.Children.Remove(sample); sample.Dispose(); }
    }
    [TestMethod] [DataRow(SecondEngine.On)]
    public void DataGridSharedXamlCssGalleryRendersInOneSurface(bool skia) => InputCompletionPagesRenderAndSettleWithoutNewSurfaces(36, skia);
    [TestMethod] [DataRow(38, SecondEngine.On)] [DataRow(40, SecondEngine.On)]
    public void CompletionGalleryPagesRenderInOneSurface(int category, bool skia) => InputCompletionPagesRenderAndSettleWithoutNewSurfaces(category, skia);
    [TestMethod] [DataRow(26, SecondEngine.On)] [DataRow(32, SecondEngine.On)] [DataRow(33, SecondEngine.On)]
    public void CompositionAndCalendarCompletionPagesRenderInOneSurface(int category, bool skia) => InputCompletionPagesRenderAndSettleWithoutNewSurfaces(category, skia);
    [TestMethod] [DataRow(SecondEngine.On)] [TestCategory("Performance")]
    public void DataGridTouchBurstRealizesOnlyTheLatestViewportBeforeOneFrame(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var reads = 0; grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<int, int>(row => { reads++; return row; }) });
        grid.ItemsSource = Enumerable.Range(0, 20000).ToArray(); scene.Children.Add(grid);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info); renderer.Attach(surface); renderer.Resize(info);
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16)));
        try
        {
            scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); scene.Arrange(new MicroSugar.Mxui.Rect(0, 0, 700, 500)); grid.Measure(640, 420); grid.Arrange(new MicroSugar.Mxui.Rect(0, 0, 640, 420)); for (var i = 0; i < 5; i++) Paint();
            grid.SelectCells(0, 0, 0, 0); grid.ScrollTo(0, 0);
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            var bounds = DrawingSemanticTree.GetBounds(scene, part)!.Value;
            var x = bounds.X + 40; var y = bounds.Y + grid.ActualColumnHeaderHeight + 170;
            scene.OnPointerPressed(new(Input.PointerPhase.Pressed, Input.PointerDeviceType.Touch) { X = x, Y = y, PointerId = 93 });
            reads = 0; var watch = Stopwatch.StartNew();
            for (var i = 1; i <= 60; i++) scene.OnPointerMoved(new(Input.PointerPhase.Moved, Input.PointerDeviceType.Touch) { X = x, Y = y - i * 3, PointerId = 93 });
            Assert.AreEqual(0, reads, "Touch moves accept offsets but do not repeatedly read/format a viewport.");
            Assert.AreEqual(180d, part.VerticalOffset, .001); Paint(); watch.Stop();
            Assert.IsTrue(reads <= 14); Assert.IsNotNull(part.FindCell(5, 0));
            scene.OnPointerReleased(new(Input.PointerPhase.Released, Input.PointerDeviceType.Touch) { X = x, Y = y - 180, PointerId = 93 });
            Assert.AreEqual(0, scene.CaptureCount);
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} 60 touch moves + one frame={watch.Elapsed.TotalMilliseconds:F3} ms; final viewport value reads={reads}. Offscreen work bound, not iOS/Android/Wasm FPS.");
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod] [DataRow(SecondEngine.On)] [TestCategory("Performance")]
    public void DataGridFrozenBandsRenderAndHitTestWithoutRebindingFrozenValues(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420, FrozenColumnCount = 2 };
        var reads = 0; var accessor = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, int>(row => { reads++; return row.Id; });
        for (var i = 0; i < 32; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20000).Select(i => new RenderSampleDataGridRowModel { Id = i }).ToArray();
        scene.Children.Add(grid); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0; void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
        void Settle() { for (var i = 0; i < 8; i++) Paint(); }
        try
        {
            grid.Arrange(new Rect(0, 0, 640, 420)); Settle();
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            var first = part.FindCell(0, 0)!; var root = first.TemplateRoot;
            var before = DrawingSemanticTree.GetBounds(scene, first)!.Value;
            long FrozenInk() { long hash = 17; for (var y = 45; y < 250; y += 5) for (var x = 5; x < 225; x += 3) hash = unchecked(hash * 31 + bitmap.GetPixel(x, y).ToArgb()); return hash; }
            var ink = FrozenInk(); var watch = new Stopwatch(); var samples = new List<double>(); reads = 0;
            for (var i = 0; i < 20; i++)
            {
                watch.Restart(); grid.ScrollTo(i % 2 == 0 ? double.MaxValue : 0, 0); Paint(); watch.Stop(); samples.Add(watch.Elapsed.TotalMilliseconds);
                Assert.AreSame(first, part.FindCell(0, 0)); Assert.AreSame(root, first.TemplateRoot);
                Assert.AreEqual(before, DrawingSemanticTree.GetBounds(scene, first)!.Value);
                Assert.AreEqual(ink, FrozenInk(), "Scrollable columns cannot paint over the frozen band.");
                Assert.IsTrue(part.RealizedCellCount <= part.RealizedRows.Count * 8);
            }
            samples.Sort(); TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} frozen two-column far-scroll+frame p50={samples[10]:F3} ms; reads={reads}; containers remain viewport-bounded.");
            Assert.IsTrue(reads <= 20 * part.RealizedRows.Count * 6, "Frozen values are retained across horizontal windows.");
            grid.ScrollTo(double.MaxValue, 0); Settle();
            using var bridge = new DrawingSemanticBridge(() => { }); bridge.SetRoot(scene);
            var nodes = bridge.Snapshot(); var edge = nodes.Single(node => node.Role == DrawingSemanticRole.Cell && node.RowIndex == 0 && node.ColumnIndex == 31);
            var point = new MicroSugar.Mxui.Point(edge.Bounds.X + edge.Bounds.Width / 2, edge.Bounds.Y + edge.Bounds.Height / 2);
            scene.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 109, X = point.X, Y = point.Y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            scene.OnPointerReleased(new(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 109, X = point.X, Y = point.Y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            Assert.AreEqual(0, grid.CurrentRowIndex); Assert.AreEqual(31, grid.CurrentColumnIndex);
            grid.FrozenColumnCount = 0; Settle(); Assert.AreEqual(0d, part.ScrollingExtentWidth - part.ExtentWidth);
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod] [DataRow(SecondEngine.On)] [TestCategory("Performance")]
    public void DataGridHorizontalOffCenterRepeatedDragsReachBothEndsWithBoundedWork(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var reads = 0;
        var accessor = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(r => { reads++; return r.Name; });
        for (var i = 0; i < 32; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20000).Select(i => new RenderSampleDataGridRowModel { Name = "Row " + i + " 中文" }).ToArray();
        scene.Children.Add(grid); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
        void Settle() { for (var i = 0; i < 8; i++) Paint(); }
        MicroSugar.Mxui.Point Origin(IDrawingElement element)
        { double x = 0, y = 0; for (var node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new(x, y); }
        void Pointer(MicroSugar.Mxui.Input.PointerPhase phase, double x, double y)
        {
            var args = new MicroSugar.Mxui.Input.PointerEventArgs(phase, MicroSugar.Mxui.Input.PointerDeviceType.Mouse)
            { PointerId = 99, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left };
            if (phase == MicroSugar.Mxui.Input.PointerPhase.Pressed) scene.OnPointerPressed(args);
            else if (phase == MicroSugar.Mxui.Input.PointerPhase.Moved) scene.OnPointerMoved(args);
            else scene.OnPointerReleased(args);
        }
        try
        {
            grid.Arrange(new Rect(0, 0, 640, 420)); Settle();
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            var bar = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
            var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
            grid.ScrollTo(180.4, 0); Settle(); reads = 0;
            var retained = part.RealizedRows.SelectMany(row => row.RealizedCells).ToArray();
            var roots = retained.Select(cell => cell.TemplateRoot).ToArray();
            var input = new List<double>(); var frames = new List<double>(); var watch = new Stopwatch();
            var bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 30; i++)
            {
                watch.Restart(); grid.ScrollTo(i % 2 == 0 ? 181.4 : 180.4, 0); watch.Stop(); input.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); Paint(); watch.Stop(); frames.Add(watch.Elapsed.TotalMilliseconds);
            }
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; input.Sort(); frames.Sort();
            Assert.AreEqual(0, reads, "Fine horizontal moves must not read, format or rebind retained values.");
            CollectionAssert.AreEqual(retained, part.RealizedRows.SelectMany(row => row.RealizedCells).ToArray());
            CollectionAssert.AreEqual(roots, retained.Select(cell => cell.TemplateRoot).ToArray());
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} horizontal fine scroll: 30 one-pixel moves; input p50={input[15]:F3} ms, next frame p50={frames[15]:F3} ms, reads={reads}, managed={bytes / 30} B/move+frame.");
            reads = 0;
            for (var i = 0; i < 20; i++) grid.ScrollTo(180.4 + (i + 1) * 120, 0);
            Assert.IsTrue(reads <= 20 * part.RealizedRows.Count, "Crossing one column binds only that entering column per row.");
            var crossingReads = reads;
            grid.ScrollTo(0, 0); Settle(); var point = Origin(track); var y = point.Y + track.LayoutRect.Height / 2;
            Pointer(MicroSugar.Mxui.Input.PointerPhase.Pressed, point.X + track.ThumbDiameter * .9, y);
            Assert.IsTrue(bar.IsDragging); reads = 0; watch.Restart();
            for (var i = 0; i < 60; i++)
                Pointer(MicroSugar.Mxui.Input.PointerPhase.Moved, point.X + track.ThumbDiameter * .9 + (track.LayoutRect.Width - track.ThumbDiameter) * (i + 1) / 61, y);
            watch.Stop(); var burstMs = watch.Elapsed.TotalMilliseconds;
            Assert.AreEqual(0, reads, "Sixty captured moves must not realize sixty intermediate column windows.");
            watch.Restart(); Paint(); watch.Stop(); var burstFrameMs = watch.Elapsed.TotalMilliseconds;
            Assert.IsTrue(reads <= part.RealizedRows.Count * 8);
            Assert.AreEqual(bar.Value, part.HorizontalOffset, .001);
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} horizontal crossing reads={crossingReads}; captured 60 moves input={burstMs:F3} ms, next frame={burstFrameMs:F3} ms, reads before/after frame=0/{reads}. Debug offscreen, not device latency.");
            Pointer(MicroSugar.Mxui.Input.PointerPhase.Released, point.X + track.LayoutRect.Width - 1, y);
            Assert.AreEqual(bar.Maximum, bar.Value, .001, "Release applies its final coordinate even without a preceding move."); Settle();
            foreach (var width in new[] { 640d, 500d })
            {
                grid.Width = width; grid.Arrange(new Rect(0, 0, width, 420)); Settle();
                for (var round = 0; round < 12; round++)
                {
                    grid.ScrollTo(bar.Maximum * (.2 + round % 3 * .3), 0); Settle(); point = Origin(track); y = point.Y + track.LayoutRect.Height / 2;
                    var grip = (round % 2 == 0 ? -.4 : .4) * track.ThumbDiameter;
                    var x = point.X + track.ThumbDiameter / 2 + bar.RangeFraction * (track.LayoutRect.Width - track.ThumbDiameter) + grip;
                    Pointer(MicroSugar.Mxui.Input.PointerPhase.Pressed, x, y); Assert.IsTrue(bar.IsDragging);
                    foreach (var right in new[] { true, false, true })
                    {
                        x = point.X + (right ? track.LayoutRect.Width - 1 : 1);
                        Pointer(MicroSugar.Mxui.Input.PointerPhase.Moved, x, y); Paint();
                        Assert.AreEqual(right ? bar.Maximum : 0, bar.Value, .001, $"width={width}, round={round}, grip={grip}, right={right}");
                        Assert.AreEqual(bar.Value, part.HorizontalOffset, .001);
                        var cell = part.FindCell(0, right ? 31 : 0)!; Assert.IsNotNull(cell);
                        Assert.IsTrue(cell.LayoutRect.X >= -.001 && cell.LayoutRect.X + cell.LayoutRect.Width <= part.LayoutRect.Width + .001, "The actual edge column fits in the rendered viewport.");
                        var endInk = bitmap.GetPixel((int)(point.X + (right ? track.LayoutRect.Width - 4 : 4)), (int)y).ToArgb();
                        var centerInk = bitmap.GetPixel((int)(point.X + track.LayoutRect.Width / 2), (int)y).ToArgb();
                        Assert.AreNotEqual(centerInk, endInk, "The thumb pixels reach the selected track end.");
                    }
                    Pointer(MicroSugar.Mxui.Input.PointerPhase.Released, point.X + 1, y);
                    Assert.AreEqual(0d, bar.Value, .001); Assert.AreEqual(0d, part.HorizontalOffset, .001);
                }
            }
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod] [DataRow(SecondEngine.On)] [TestCategory("Performance")]
    public void DataGridVerticalScrollAndCapturedDragReportBoundedWork(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var reads = 0;
        var accessor = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(r => { reads++; return r.Name; });
        for (var i = 0; i < 32; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120), Binding = accessor });
        grid.ItemsSource = Enumerable.Range(0, 20000).Select(i => new RenderSampleDataGridRowModel { Name = "Row " + i + " 中文" }).ToArray();
        scene.Children.Add(grid); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0;
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle() { for (var i = 0; i < 8; i++) Paint(); }
        MicroSugar.Mxui.Point Origin(IDrawingElement element)
        { double x = 0, y = 0; for (var node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new(x, y); }
        try
        {
            grid.Arrange(new Rect(0, 0, 640, 420)); Settle(); grid.ScrollTo(0, 180.4); Settle();
            var watch = new Stopwatch(); var input = new List<double>(); var frames = new List<double>();
            var bytes = GC.GetAllocatedBytesForCurrentThread(); reads = 0;
            for (var i = 0; i < 30; i++)
            {
                watch.Restart(); grid.ScrollTo(0, i % 2 == 0 ? 181.4 : 180.4); watch.Stop(); input.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); Paint(); watch.Stop(); frames.Add(watch.Elapsed.TotalMilliseconds);
            }
            var fineReads = reads; bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; input.Sort(); frames.Sort();
            Assert.AreEqual(0, fineReads, "No value reads for one-pixel moves inside an unchanged row window.");
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} vertical fine scroll: 30 one-pixel moves in the same row window; input p50={input[15]:F3} ms, next frame p50={frames[15]:F3} ms, reads={fineReads}, managed={bytes / 30} B/move+frame.");
            grid.ScrollTo(0, 180.4); Settle(); reads = 0; input.Clear(); frames.Clear(); bytes = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 30; i++)
            {
                watch.Restart(); grid.ScrollTo(0, 180.4 + (i + 1) * grid.RowHeight); watch.Stop(); input.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); Paint(); watch.Stop(); frames.Add(watch.Elapsed.TotalMilliseconds);
            }
            var crossingReads = reads; bytes = GC.GetAllocatedBytesForCurrentThread() - bytes; input.Sort(); frames.Sort();
            Assert.IsTrue(crossingReads <= 30 * 8, "Only the entering row's visible cells are rebound.");
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} vertical crossing scroll: 30 one-row moves; input p50={input[15]:F3} ms, next frame p50={frames[15]:F3} ms, reads={crossingReads}, managed={bytes / 30} B/move+frame.");
            grid.ScrollTo(0, 0); Settle();
            var bar = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar");
            var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track"); var origin = Origin(track);
            var x = origin.X + track.LayoutRect.Width / 2; var y = origin.Y + track.ThumbDiameter / 2;
            long BodyInk()
            { long hash = 17; for (var py = 80; py < 320; py += 5) for (var px = 10; px < 400; px += 3) hash = unchecked(hash * 31 + bitmap.GetPixel(px, py).ToArgb()); return hash; }
            var beforeBurstInk = BodyInk();
            scene.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 97, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            var count = 0; scene.Invalidated += Count; void Count(object? sender, EventArgs e) => count++;
            reads = 0; bytes = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
            for (var i = 0; i < 60; i++)
            {
                y = origin.Y + track.ThumbDiameter / 2 + (track.LayoutRect.Height - track.ThumbDiameter) * (i + 1) / 61;
                scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 97, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            }
            watch.Stop(); var burstMs = watch.Elapsed.TotalMilliseconds; var beforePaintReads = reads;
            Assert.AreEqual(0, beforePaintReads, "Captured scrollbar moves coalesce visual realization until the frame.");
            watch.Restart(); Paint(); watch.Stop(); var burstFrameMs = watch.Elapsed.TotalMilliseconds;
            bytes = GC.GetAllocatedBytesForCurrentThread() - bytes;
            Assert.IsTrue(reads <= 14 * 8, "One latest-offset viewport is rebound, not sixty queued viewports.");
            Assert.AreEqual(bar.Value, grid.TemplateNameScope.Get<DrawingDataGridPresenter>("PART_DataGridPresenter").VerticalOffset, .001);
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} captured vertical drag: 60 routed moves before one frame; input={burstMs:F3} ms, next frame={burstFrameMs:F3} ms, reads before/after frame={beforePaintReads}/{reads}, invalidations={count}, managed={bytes} B/burst+frame. Debug offscreen, not device latency.");
            scene.Invalidated -= Count;
            var part = grid.TemplateNameScope.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            Assert.IsTrue(part.RealizedRows.All(row => row.ItemIndex >= (int)(part.VerticalOffset / grid.RowHeight) - 1));
            var renderedCell = part.RealizedRows.First().RealizedCells.First();
            Assert.AreEqual(((RenderSampleDataGridRowModel)renderedCell.DataContext!).Name, renderedCell.DisplayText, "First frame uses the latest row's value.");
            Assert.AreNotEqual(beforeBurstInk, BodyInk(), "Latest rows must produce new pixels in the first following frame.");
            reads = 0; Paint(); Assert.AreEqual(0, reads, "No repeated realization on the next idle frame.");
            y = origin.Y + track.LayoutRect.Height / 2;
            scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 97, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            Assert.AreEqual(0, reads);
            scene.OnPointerReleased(new(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 97, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            Assert.IsTrue(reads > 0, "Release flushes the final offset without waiting for another frame.");
            Assert.IsTrue(part.RealizedRows.All(row => row.ItemIndex >= (int)(part.VerticalOffset / grid.RowHeight) - 1)); Settle();
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod] [DataRow(SecondEngine.On)]
    public void DataGridPendingDragSurvivesSurfaceReattachAndCancelsOnPageDisposal(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420, ItemsSource = Enumerable.Range(0, 1000).ToArray() };
        grid.Columns.Add(new DrawingDataGridTextColumn { Header = "ID", Width = GridLength.Pixels(120), Binding = new DrawingDataGridValueAccessor<int, int>(r => r) });
        scene.Children.Add(grid); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine(); var surface = new Surface(graphics, info);
        renderer.Attach(surface); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0; void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100)));
        try
        {
            grid.Arrange(new Rect(0, 0, 640, 420)); for (var i = 0; i < 8; i++) Paint();
            var bar = grid.TemplateNameScope!.Get<DrawingScrollBar>("PART_VerticalScrollBar");
            // Scrollbar input is local to the owner. The template's arrow gutters and
            // nested chrome offset must be included when targeting its thumb.
            var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track");
            double trackX = 0, trackY = 0;
            for (IDrawingElement? node = track; node is not null && !ReferenceEquals(node, bar); node = node.VisualParent)
            { trackX += node.LayoutRect.X; trackY += node.LayoutRect.Y; }
            bar.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 98, X = trackX + track.LayoutRect.Width / 2, Y = trackY + track.ThumbDiameter / 2, Button = MicroSugar.Mxui.Input.MouseButton.Left });
            bar.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 98, X = trackX + track.LayoutRect.Width / 2, Y = trackY + track.LayoutRect.Height / 2 });
            Assert.IsTrue(bar.IsDragging); var part = grid.TemplateNameScope.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            Assert.AreEqual(0, part.RealizedRows.Min(row => row.ItemIndex)); Assert.IsTrue(part.VerticalOffset > 1000);
            renderer.Detach(); renderer.Attach(surface); renderer.Resize(info); for (var i = 0; i < 8; i++) Paint();
            Assert.IsTrue(part.RealizedRows.All(row => row.ItemIndex >= (int)(part.VerticalOffset / grid.RowHeight) - 1), "Reattaching the same-size surface realizes the accepted offset.");
            bar.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 98, X = trackX + track.LayoutRect.Width / 2, Y = trackY + track.LayoutRect.Height * .75 });
            scene.Children.Remove(grid); grid.Dispose(); Paint(); // A retired page cannot remain in the pending frame queue.
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod] [DataRow(SecondEngine.On)]
    public void DataGridScrollbarTracksAndPointerEndpointsFollowTheRenderedViewport(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420, ItemsSource = Enumerable.Range(0, 1000).ToArray() };
        for (var i = 0; i < 32; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120) });
        scene.Children.Add(grid); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0;
        void Settle() { for (var i = 0; i < 8; i++) renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        MicroSugar.Mxui.Point Origin(IDrawingElement element)
        { double x = 0, y = 0; for (var node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new(x, y); }
        try
        {
            foreach (var size in new[] { new MicroSugar.Mxui.Size(640, 420), new MicroSugar.Mxui.Size(500, 300) })
            {
                grid.Width = size.Width; grid.Height = size.Height; grid.Arrange(new Rect(0, 0, size.Width, size.Height)); Settle();
                var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
                var horizontal = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_HorizontalScrollBar");
                var vertical = grid.TemplateNameScope.Get<DrawingScrollBar>("PART_VerticalScrollBar");
                Assert.AreEqual(part.LayoutRect.Height, vertical.LayoutRect.Height, .001, "Rendered vertical track fills the available table height.");
                Assert.AreEqual(part.LayoutRect.Width, horizontal.LayoutRect.Width, .001);
                grid.ScrollTo(double.MaxValue, double.MaxValue); Settle();
                Assert.AreEqual(1d, horizontal.RangeFraction, .001); Assert.AreEqual(1d, vertical.RangeFraction, .001);
                foreach (var bar in new[] { horizontal, vertical })
                {
                    bar.Value = 0; Settle();
                    var track = bar.TemplateNameScope!.Get<DrawingRangePresenter>("PART_Track"); var point = Origin(track);
                    var isVertical = bar.Orientation == Orientation.Vertical;
                    var x = point.X + (isVertical ? track.LayoutRect.Width / 2 : track.ThumbDiameter / 2);
                    var y = point.Y + (isVertical ? track.ThumbDiameter / 2 : track.LayoutRect.Height / 2);
                    scene.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 91, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
                    x = point.X + (isVertical ? track.LayoutRect.Width / 2 : track.LayoutRect.Width - track.ThumbDiameter / 2);
                    y = point.Y + (isVertical ? track.LayoutRect.Height - track.ThumbDiameter / 2 : track.LayoutRect.Height / 2);
                    var endX = (int)(point.X + (isVertical ? track.LayoutRect.Width / 2 : track.LayoutRect.Width - 4));
                    var endY = (int)(point.Y + (isVertical ? track.LayoutRect.Height - 4 : track.LayoutRect.Height / 2));
                    var beforeEnd = bitmap.GetPixel(endX, endY).ToArgb();
                    var middle = bitmap.GetPixel((int)(point.X + track.LayoutRect.Width / 2), (int)(point.Y + track.LayoutRect.Height / 2)).ToArgb();
                    Assert.AreEqual(middle, beforeEnd, "Track background continues to the endpoint; thumb-center travel must not shorten its background.");
                    scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 91, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
                    scene.OnPointerReleased(new(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 91, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
                    Settle(); Assert.AreEqual(bar.Maximum, bar.Value, .001); Assert.AreEqual(1d, bar.RangeFraction, .001);
                    Assert.AreEqual(bar.Value, isVertical ? part.VerticalOffset : part.HorizontalOffset, .001);
                    Assert.AreNotEqual(beforeEnd, bitmap.GetPixel(endX, endY).ToArgb(), "The rendered thumb reaches the track endpoint, not only its numeric Value.");
                }
            }
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(SecondEngine.On)]
    public void DataGridTwoAxisVirtualizationRenderingEditingAndIdleAreViewportBounded(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var grid = new DrawingDataGrid { Width = 640, Height = 420 };
        var rows = Enumerable.Range(0, 20000).Select(i => new RenderSampleDataGridRowModel { Id = i, Name = "Row " + i + " 中文", Amount = i, Status = "Ready" }).ToArray();
        var accessor = new DrawingDataGridValueAccessor<RenderSampleDataGridRowModel, string>(r => r.Name, (r, v) => r.Name = v, DrawingDataGridValueParsers.String, nameof(RenderSampleDataGridRowModel.Name));
        for (var i = 0; i < 1000; i++) grid.Columns.Add(new DrawingDataGridTextColumn { Header = "Column " + i, Width = GridLength.Pixels(120), Binding = accessor });
        grid.Columns[0].Width = GridLength.Auto; grid.Columns[0].Header = "A long auto-sized header 中文";
        grid.ItemsSource = rows; var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info); renderer.Attach(surface); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0; var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle() { for (var i = 0; i < 6; i++) Paint(); var stable = invalidations; Paint(); Paint(); Assert.AreEqual(stable, invalidations, "No idle layout/paint loop."); }
        var watch = new Stopwatch(); var coldBytes = GC.GetAllocatedBytesForCurrentThread(); watch.Start(); scene.Children.Add(grid); grid.Arrange(new Rect(0, 0, 640, 420)); watch.Stop(); var attachMs = watch.Elapsed.TotalMilliseconds;
        coldBytes = GC.GetAllocatedBytesForCurrentThread() - coldBytes;
        try
        {
            watch.Restart(); Paint(); watch.Stop(); var firstMs = watch.Elapsed.TotalMilliseconds; Settle();
            var part = grid.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter"); var gridRoot = grid.TemplateRoot;
            Assert.IsTrue(grid.RealizedRowCount <= 14); Assert.IsTrue(grid.RealizedCellCount <= 14 * 8);
            var firstCell = part.FindCell(0, 0)!; Assert.IsTrue(firstCell.LayoutRect.Width > 120, "Auto must use backend header/text measurements, not a fixed estimate.");
            var retained = part.RealizedRows.SelectMany(r => r.RealizedCells).Select(c => c.TemplateRoot).ToArray();
            var inputMs = new List<double>(); var frameMs = new List<double>(); var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 20; i++)
            {
                watch.Restart(); grid.ScrollTo(i % 2 == 0 ? 0 : 118000, i % 2 == 0 ? 36000 : 684000); watch.Stop(); inputMs.Add(watch.Elapsed.TotalMilliseconds);
                watch.Restart(); Paint(); watch.Stop(); frameMs.Add(watch.Elapsed.TotalMilliseconds);
                Assert.AreEqual(gridRoot, grid.TemplateRoot); Assert.IsTrue(grid.RealizedCellCount <= 14 * 8);
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated; inputMs.Sort(); frameMs.Sort();
            Assert.IsTrue(part.RealizedRows.SelectMany(r => r.RealizedCells).Any(c => retained.Contains(c.TemplateRoot)), "Far scrolling must retain cell template instances.");
            grid.ScrollTo(0, 0); Settle();
            var before = invalidations; watch.Restart(); rows[0].Name = "Updated 中文"; watch.Stop(); var updateMs = watch.Elapsed.TotalMilliseconds;
            Assert.AreEqual("Updated 中文", part.FindCell(0, 0)!.DisplayText); Assert.IsTrue(invalidations - before <= 1, "One cell update coalesces scene notifications."); Paint();
            grid.SelectedIndex = 0; grid.CurrentColumnIndex = 0; Assert.IsTrue(grid.BeginEdit()); var editor = (DrawingTextBox)part.FindCell(0, 0)!.Content!;
            editor.Text = "Edited 中文"; Assert.IsTrue(grid.CommitEdit()); Assert.AreEqual("Edited 中文", rows[0].Name); Settle();
            watch.Restart(); grid.SortBy(grid.Columns[0]); watch.Stop(); var sortMs = watch.Elapsed.TotalMilliseconds; Settle();
            var nonwhite = 0; for (var y = 10; y < 410; y += 8) for (var x = 10; x < 630; x += 8) if (bitmap.GetPixel(x, y).ToArgb() != System.Drawing.Color.White.ToArgb()) nonwhite++;
            Assert.IsTrue(nonwhite > 50, "Headers, rows and cells must produce visible pixels on both backends.");
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} DataGrid 20000 rows x 1000 columns, one 700x500 surface: attach={attachMs:F3} ms/{coldBytes} bytes; first render={firstMs:F3} ms; " +
                $"20 warm far scrolls synchronous p50/p90={inputMs[10]:F3}/{inputMs[18]:F3} ms; next full frame p50/p90={frameMs[10]:F3}/{frameMs[18]:F3} ms; managed={allocated / 20} bytes/scroll+frame; " +
                $"one cell update={updateMs:F3} ms; sort={sortMs:F3} ms; realized rows/cells={grid.RealizedRowCount}/{grid.RealizedCellCount}; sampled ink={nonwhite}. Debug offscreen, not device latency/FPS.");
        }
        finally { renderer.Detach(); scene.Children.Remove(grid); }
    }
    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(SecondEngine.On)]
    public void TimePickerPointerSpinsUpdateDigitsInTheNextFrameWithoutRebuildingEditors(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingTimePicker { Width = 200, Height = 32, SelectedTime = new TimeSpan(10, 20, 30), UseSeconds = true, CultureName = "en-US" };
        scene.Children.Add(picker); var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        renderer.Attach(new Surface(graphics, info)); renderer.Resize(info); scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var frame = 0; var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle()
        {
            // The picker forwards its own focus to an editor. Use nonediting
            // chrome within the same input ownership scope for the idle check.
            Paint();
            var chrome = (DrawingElement)picker.TemplateRoot!;
            chrome.Focusable = true;
            Assert.IsTrue(scene.RestoreLogicalFocus(chrome));
            for (var i = 0; i < 6; i++) Paint();
            var stable = invalidations; Paint(); Paint(); Assert.AreEqual(stable, invalidations);
        }
        MicroSugar.Mxui.Point Origin(IDrawingElement element)
        { double x = 0, y = 0; for (var node = element; node is not null && !ReferenceEquals(node, scene); node = node.VisualParent) { x += node.LayoutRect.X; y += node.LayoutRect.Y; } return new(x, y); }
        long Ink(DrawingTextBox editor)
        {
            var point = Origin(editor); long hash = 17;
            for (var y = (int)point.Y + 5; y < (int)(point.Y + editor.LayoutRect.Height) - 5; y++)
                for (var x = (int)point.X + 6; x < (int)(point.X + editor.LayoutRect.Width) - 6; x++)
                    hash = unchecked(hash * 31 + bitmap.GetPixel(x, y).ToArgb());
            return hash;
        }
        try
        {
            Settle(); picker.IsDropDownOpen = true; Settle();
            var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); var presenter = (DrawingTimePickerPresenter)popup.Content!; MicroSugar.Mxui.Tests.DrawingPickerTestTemplates.UseSpinners(presenter);
            Settle();
            var presenterRoot = presenter.TemplateRoot; var watch = new Stopwatch();
            foreach (var name in new[] { "PART_Hour", "PART_Minute", "PART_Second" })
            {
                var number = presenter.TemplateNameScope!.Get<DrawingNumericUpDown>(name); var root = number.TemplateRoot;
                var editor = number.TemplateNameScope!.Get<DrawingTextBox>("PART_TextBox"); var editorRoot = editor.TemplateRoot;
                var up = number.TemplateNameScope.Get<DrawingRepeatButton>("PART_IncreaseButton"); var down = number.TemplateNameScope.Get<DrawingRepeatButton>("PART_DecreaseButton");
                var inputMs = new List<double>(); var paintMs = new List<double>(); var notices = 0;
                EventHandler count = (_, _) => notices++; scene.Invalidated += count;
                var allocated = GC.GetAllocatedBytesForCurrentThread();
                try
                {
                    for (var i = 0; i < 12; i++)
                    {
                        var direction = i / 3 % 2 == 0 ? 1 : -1; var button = direction > 0 ? up : down;
                        var point = Origin(button); var x = point.X + button.LayoutRect.Width / 2; var y = point.Y + button.LayoutRect.Height / 2;
                        var expected = number.Value + direction; var ink = Ink(editor); watch.Restart();
                        scene.OnPointerMoved(new(MicroSugar.Mxui.Input.PointerPhase.Moved, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 1, X = x, Y = y });
                        scene.OnPointerPressed(new(MicroSugar.Mxui.Input.PointerPhase.Pressed, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 1, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
                        scene.OnPointerReleased(new(MicroSugar.Mxui.Input.PointerPhase.Released, MicroSugar.Mxui.Input.PointerDeviceType.Mouse) { PointerId = 1, X = x, Y = y, Button = MicroSugar.Mxui.Input.MouseButton.Left });
                        watch.Stop(); inputMs.Add(watch.Elapsed.TotalMilliseconds);
                        Assert.AreEqual(expected, number.Value); Assert.AreEqual(expected!.Value.ToString("00", System.Globalization.CultureInfo.InvariantCulture), editor.Text);
                        Assert.IsTrue(picker.IsDropDownOpen, "Spinner clicks must not dismiss the popup.");
                        watch.Restart(); Paint(); watch.Stop(); paintMs.Add(watch.Elapsed.TotalMilliseconds);
                        Assert.AreNotEqual(ink, Ink(editor), "The new digits must appear in the first following frame, not after a delayed commit.");
                        Assert.AreSame(root, number.TemplateRoot); Assert.AreSame(editorRoot, editor.TemplateRoot); Assert.AreSame(presenterRoot, presenter.TemplateRoot);
                    }
                    allocated = GC.GetAllocatedBytesForCurrentThread() - allocated; inputMs.Sort(); paintMs.Sort();
                    Assert.IsTrue(notices <= 48, "Twelve click/next-frame pairs must not publish each intermediate template/editor invalidation.");
                    TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} {name}, 12 routed pointer click pairs: input p50/p90={inputMs[6]:F3}/{inputMs[10]:F3} ms; " +
                        $"next full frame p50/p90={paintMs[6]:F3}/{paintMs[10]:F3} ms; managed={allocated / 12} bytes/click+frame+pixel/assert checks; invalidations={notices}. Not device latency.");
                }
                finally { scene.Invalidated -= count; }
            }
            Assert.AreEqual(new TimeSpan(10, 20, 30), picker.SelectedTime, "Spinner edits remain pending until OK/Enter.");
            picker.IsDropDownOpen = false; Settle();
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(SecondEngine.On)]
    public void DatePickerColdAndRetainedPopupOpenReportSeparateCosts(bool skia)
    {
        using var bitmap = new Bitmap(700, 500); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene);
        using var picker = new DrawingDatePicker { Width = 200, Height = 32, SelectedDate = new DateTime(2026, 10, 5), CultureName = "zh-CN" };
        picker.BlackoutDates.Add(new DateRange(new DateTime(2026, 10, 10), new DateTime(2026, 10, 12)));
        scene.Children.Add(picker);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 500), 700, 500, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info); renderer.Attach(surface); renderer.Resize(info);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty); var frame = 0; var invalidations = 0;
        scene.Invalidated += (_, _) => invalidations++;
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle() { for (var i = 0; i < 6; i++) Paint(); var stable = invalidations; Paint(); Paint(); Assert.AreEqual(stable, invalidations); }
        var stages = new Dictionary<string, double>(); var savedSink = RenderPerformanceDiagnostics.Sink;
        try
        {
            Settle(); var popup = picker.LogicalChildren.OfType<DrawingPopup>().Single(); Assert.IsNull(popup.Content);
            RenderPerformanceDiagnostics.Sink = (stage, _, elapsed) => stages[stage] = stages.GetValueOrDefault(stage) + elapsed.TotalMilliseconds;
            var watch = new Stopwatch(); var coldBytes = GC.GetAllocatedBytesForCurrentThread(); watch.Start(); picker.IsDropDownOpen = true; watch.Stop();
            coldBytes = GC.GetAllocatedBytesForCurrentThread() - coldBytes; var coldMs = watch.Elapsed.TotalMilliseconds;
            watch.Restart(); Paint(); watch.Stop(); var firstFrameMs = watch.Elapsed.TotalMilliseconds; Settle();
            var calendar = picker.Calendar; var calendarRoot = calendar.TemplateRoot;
            var days = calendar.TemplateNameScope!.Get<DrawingCalendarPresenter>("PART_Days").Children.OfType<DrawingCalendarDayButton>().ToArray();
            var dayRoots = days.Select(d => d.TemplateRoot).ToArray(); Assert.AreEqual(42, days.Length);
            Assert.IsTrue(dayRoots.All(root => root is not null), "Every published date cell must have its appearance before rendering.");
            var dayPresenters = days.Select(day => day.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")).ToArray();
            Assert.IsTrue(dayPresenters.All(part => part is not null && !part.RecognizesAccessKey),
                "Date cells retain the content part inside the current Grid template without access-key parsing.");
            Assert.IsTrue(calendar.LayoutRect.Width > 0); Assert.IsTrue(days.Any(d => d.Content?.ToString() == "5" && d.IsSelected));
            Assert.IsTrue(days.Any(d => d.Content?.ToString() == "10" && d.IsCurrentMonth && !d.IsEnabled));
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")} cold synchronous open={coldMs:F3} ms / {coldBytes} bytes; first render={firstFrameMs:F3} ms; " +
                string.Join(", ", stages.Select(s => $"{s.Key}={s.Value:F3} ms")));
            picker.IsDropDownOpen = false; Settle(); stages.Clear(); var warm = new List<double>(); long warmBytes = 0;
            for (var i = 0; i < 10; i++)
            {
                var allocated = GC.GetAllocatedBytesForCurrentThread(); watch.Restart(); picker.IsDropDownOpen = true; watch.Stop();
                warm.Add(watch.Elapsed.TotalMilliseconds); warmBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
                Settle(); Assert.AreSame(calendarRoot, calendar.TemplateRoot);
                CollectionAssert.AreEqual(dayRoots, days.Select(d => d.TemplateRoot).ToArray());
                CollectionAssert.AreEqual(dayPresenters, days.Select(d => d.TemplateNameScope!.Find<DrawingContentPresenter>("PART_ContentPresenter")).ToArray());
                picker.IsDropDownOpen = false; Settle();
            }
            warm.Sort(); TestContext.WriteLine($"Warm synchronous open p50={warm[5]:F3} ms / p90={warm[8]:F3} ms / {warmBytes / 10} bytes; " +
                string.Join(", ", stages.Select(s => $"{s.Key}={s.Value / 10:F3} ms/open")) + ". No device or click-to-present latency claim.");
        }
        finally { RenderPerformanceDiagnostics.Sink = savedSink; renderer.Detach(); }
    }

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(29, SecondEngine.On)] [DataRow(30, SecondEngine.On)] [DataRow(31, SecondEngine.On)] [DataRow(32, SecondEngine.On)]
    [DataRow(33, SecondEngine.On)] [DataRow(34, SecondEngine.On)] [DataRow(35, SecondEngine.On)] [DataRow(36, SecondEngine.On)]
    public void InputCompletionPagesRenderAndSettleWithoutNewSurfaces(int category, bool skia)
        => RenderCompletionPage(category, skia, new RenderSampleGalleryPage(category, _ => { }));

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(SecondEngine.On)]
    public void ToolBarOverflowResizeAndSourceUpdatesConvergeWithoutRebuildingCommands(bool skia)
    {
        using var bitmap = new Bitmap(700, 360); using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null); using var styles = AntDesignStyles.Attach(scene); using var bar = new DrawingToolBar { Width = 320, Height = 44 };
        var source = new System.Collections.ObjectModel.ObservableCollection<object>(Enumerable.Range(0, 8).Select(_ => new object()));
        var factories = 0;
        bar.ItemTemplate = new DrawingDataTemplate(_ => { factories++; return new DrawingButton { Content = "Command", Width = 90, Height = 40 }; });
        bar.ItemsSource = source; scene.Children.Add(bar);
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 360), 700, 360, 1, 1, 1);
        var renderer = scene.CreateRenderer(); if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info); renderer.Attach(surface); renderer.Resize(info);
        scene.OnLoaded(); scene.OnGotFocus(EventArgs.Empty);
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        var frame = 0;
        // Advance the virtual clock: zero-delta frames intentionally keep focus/brush
        // transitions alive and are not evidence of a layout invalidation loop.
        void Paint() { graphics.Clear(System.Drawing.Color.White); renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 100), TimeSpan.FromMilliseconds(100))); }
        void Settle()
        {
            bar.Measure(bar.Width, 44); bar.Arrange(new Rect(0, 0, bar.Width, 44));
            for (var pass = 0; pass < 6; pass++) Paint();
            var settled = invalidations; Paint(); Paint();
            Assert.AreEqual(settled, invalidations, "ToolBar layout must settle rather than keep scheduling frames.");
        }
        try
        {
            Settle(); Assert.IsTrue(bar.HasOverflowItems); var initial = bar.Items.ToArray();
            var timings = new List<double>(); var watch = new Stopwatch(); var allocations = GC.GetAllocatedBytesForCurrentThread();
            for (var index = 0; index < 30; index++)
            {
                watch.Restart(); bar.Width = index % 2 == 0 ? 180 : 620;
                Settle(); bar.IsOverflowOpen = true;
                var overflowButton = bar.TemplateNameScope!.Get<DrawingButton>("PART_OverflowButton");
                Assert.IsTrue(bar.IsOverflowOpen, $"cycle={index}; width={bar.Width}; overflow={bar.OverflowItems.Count}; button visible={overflowButton.IsVisible}, input={overflowButton.IsInputEnabled}, root={DrawingTree.GetVisualRoot(overflowButton)?.GetType().Name}, slot={overflowButton.LayoutRect}");
                Settle();
                bar.IsOverflowOpen = false; Settle(); timings.Add(watch.Elapsed.TotalMilliseconds);
            }
            allocations = GC.GetAllocatedBytesForCurrentThread() - allocations;
            Assert.AreEqual(8, factories); CollectionAssert.AreEqual(initial, bar.Items.ToArray());
            source.Move(0, 7); Settle(); Assert.AreEqual(8, factories); Assert.AreSame(initial[0], bar.Items[7]);
            source.Add(new object()); Settle(); Assert.AreEqual(9, factories);
            source.RemoveAt(0); Settle(); Assert.IsTrue(initial[1].IsDisposed);
            timings.Sort();
            TestContext.WriteLine($"ToolBar {(skia ? "Skia CPU" : "Native GDI+")}, single 700x360 surface, 8 commands: " +
                $"30 resize/open/close cycles incl. convergence frames, p50={timings[15]:F3} ms, p95={timings[28]:F3} ms, " +
                $"managed={allocations / 30} bytes/cycle; initial factories=8, resize/open/close extra factories=0.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(4, SecondEngine.On)]
    [DataRow(6, SecondEngine.On)]
    [DataRow(12, SecondEngine.On)]
    public void GalleryUpdatesSettleAndReportFramePercentiles(int category, bool skia)
    {
        using var bitmap = new Bitmap(700, 760);
        using var graphics = Graphics.FromImage(bitmap);
        using var scene = new DrawingScene(null);
        using var styles = AntDesignStyles.Attach(scene);
        var page = new RenderSampleGalleryPage(category, _ => { });
        page.Height = page.PageHeight;
        page.MinWidth = page.MinimumPageWidth;
        using var viewport = new DrawingScrollViewer { Content = page };
        scene.Children.Add(viewport);
        scene.SizeChanged += (_, _) => viewport.Arrange(new Rect(0, 0, 700, 760));
        var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(700, 760), 700, 760, 1, 1, 1);
        var renderer = scene.CreateRenderer();
        if (skia) renderer = renderer.UseSecondEngine();
        var surface = new Surface(graphics, info);
        renderer.Attach(surface); renderer.Resize(info);
        var invalidations = 0;
        scene.Invalidated += (_, _) => invalidations++;
        var number = 0;
        void Paint()
        {
            graphics.Clear(System.Drawing.Color.White);
            renderer.Render(new(++number, TimeSpan.Zero, TimeSpan.Zero));
        }
        try
        {
            for (var warm = 0; warm < 5; warm++) Paint();
            var settled = invalidations;
            Paint(); Paint();
            Assert.AreEqual(settled, invalidations, "A stable page must not keep scheduling layout frames.");
            var samples = new List<double>();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            var watch = new Stopwatch();
            for (var iteration = 0; iteration < 40; iteration++)
            {
                watch.Restart();
                page.PageStatus.Text = "Selected index: " + iteration;
                Paint(); Paint(); // pending font metrics and its committed layout
                samples.Add(watch.Elapsed.TotalMilliseconds);
                settled = invalidations;
                Paint();
                Assert.AreEqual(settled, invalidations, "Text updates must converge, not repaint indefinitely.");
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            samples.Sort();
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")}, category {category}, 700x760: " +
                $"40 status updates (2 frames/update), p50={samples[20]:F3} ms, p95={samples[37]:F3} ms, " +
                $"max={samples[^1]:F3} ms, managed={allocated / 40} bytes/update (including convergence-check frame); surface sessions={surface.Sessions}");
        }
        finally
        {
            renderer.Detach();
            page.Dispose();
        }
    }

    [TestMethod]
    [TestCategory("Performance")]
    [DataRow(1, SecondEngine.On)]
    [DataRow(2, SecondEngine.On)]
    [DataRow(4, SecondEngine.On)]
    public void BoundedMultipleSurfacesReportCostsWithoutCrossSceneInvalidation(int count, bool skia)
    {
        // Keep total backing pixels and primitive count constant. This measures full exposure,
        // not native window composition, IME coordination, or a browser/device GPU.
        var entries = new List<(DrawingScene Scene, DrawingPanel Target, IRenderSurfaceRenderer Renderer,
            Bitmap Bitmap, Graphics Graphics, Surface Surface)>();
        var invalidations = new int[count];
        try
        {
            for (var index = 0; index < count; index++)
            {
                var width = count == 4 ? 350 : 700;
                var height = count == 1 ? 760 : 380;
                var bitmap = new Bitmap(width, height);
                var graphics = Graphics.FromImage(bitmap);
                var scene = new DrawingScene(null);
                var renderer = scene.CreateRenderer();
                if (skia) renderer = renderer.UseSecondEngine();
                var info = new RenderSurfaceInfo(new MicroSugar.Mxui.Size(width, height), width, height, 1, 1, 1);
                var surface = new Surface(graphics, info);
                var target = new DrawingPanel();
                entries.Add((scene, target, renderer, bitmap, graphics, surface));
                for (var item = 0; item < 96 / count; item++)
                {
                    var tile = item == 0 ? target : new DrawingPanel();
                    tile.Background = new MicroSugar.Mxui.Media.SolidColorBrush(MicroSugar.Mxui.Media.Color.FromArgb(255, 24, 144, 255));
                    scene.Children.Add(tile);
                    tile.Arrange(new Rect(item % 8 * 40, item / 8 * 28, 32, 20));
                }
                renderer.Attach(surface); renderer.Resize(info);
            }
            var frame = 0;
            void PaintAll()
            {
                frame++;
                foreach (var entry in entries) entry.Renderer.Render(new(frame, TimeSpan.Zero, TimeSpan.Zero));
            }
            for (var warm = 0; warm < 3; warm++) PaintAll();
            for (var index = 0; index < count; index++)
            {
                var slot = index;
                entries[index].Scene.Invalidated += (_, _) => invalidations[slot]++;
            }
            var samples = new List<double>();
            var watch = new Stopwatch();
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var iteration = 0; iteration < 30; iteration++)
            {
                entries[0].Target.Opacity = iteration % 2 == 0 ? 0.75 : 1;
                watch.Restart(); PaintAll(); samples.Add(watch.Elapsed.TotalMilliseconds);
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            Assert.IsTrue(invalidations[0] > 0);
            Assert.IsTrue(invalidations.Skip(1).All(value => value == 0), "One scene must not schedule its siblings.");
            var settled = invalidations[0]; PaintAll(); PaintAll();
            Assert.AreEqual(settled, invalidations[0], "Exposure must not cause a redraw loop.");
            samples.Sort();
            TestContext.WriteLine($"{(skia ? "Skia CPU" : "Native GDI+")}, {count} surfaces, 532000 total pixels / 96 tiles: " +
                $"30 full-exposure batches, p50={samples[15]:F3} ms, p95={samples[28]:F3} ms, " +
                $"managed={allocated / 30} bytes/batch");
        }
        finally
        {
            foreach (var entry in entries)
            {
                try { entry.Renderer.Detach(); }
                finally
                {
                    try { entry.Scene.Dispose(); }
                    finally { entry.Graphics.Dispose(); entry.Bitmap.Dispose(); }
                }
            }
        }
    }
}
