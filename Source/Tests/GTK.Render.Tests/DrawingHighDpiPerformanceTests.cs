using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GTK.Rendering;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;

/// <summary>Full shared gallery at its normal logical viewport; offscreen CPU costs, not presentation latency.</summary>
[TestClass]
[DoNotParallelize]
public class DrawingHighDpiPerformanceTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod, TestCategory("Performance"), DataRow(false), DataRow(true)]
    public void DataGridScrollUsesNegotiatedDamageAtNormalHighDpiViewport(bool diagnostics)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, 2200, 2800);
        using var native = new Cairo.Context(pixels); native.Scale(2, 2);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer(); using var page = new RenderSampleGalleryPage(36, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var frame = 0;
        var previousSink = RenderPerformanceDiagnostics.Sink;
        var stages = new Dictionary<string, double>();
        var fallbacks = new Dictionary<string, int>();
        void Paint(Rect? damage = null) => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16), damage));
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize)); Paint(); Paint(); Paint();
            var table = Descendants(page).OfType<DrawingDataGrid>().First();
            var presenter = table.TemplateNameScope!.Get<DrawingDataGridPresenter>("PART_DataGridPresenter");
            var bounds = DrawingSemanticTree.GetBounds(scene, presenter)!.Value;
            var times = new double[60]; var full = 0; double area = 0; long allocated = 0;
            RenderPerformanceDiagnostics.Sink = diagnostics ? (stage, owner, elapsed) =>
            {
                if (stage == "Scene.Damage.Full")
                { fallbacks.TryGetValue(owner, out var count); fallbacks[owner] = count + 1; }
                stages.TryGetValue(stage, out var sum); stages[stage] = sum + elapsed.TotalMilliseconds;
            } : null;
            for (var i = -12; i < times.Length; i++)
            {
                var beforeBytes = GC.GetAllocatedBytesForCurrentThread(); var start = Stopwatch.GetTimestamp();
                for (var input = 0; input < 3; input++) scene.OnPointerWheelChanged(new(Input.PointerPhase.WheelChanged, Input.PointerDeviceType.Mouse)
                    { X = bounds.X + 120, Y = bounds.Y + table.ActualColumnHeaderHeight + 12, DeltaY = -8 });
                var damage = scene.PendingDamage;
                if (damage is { } dirty)
                {
                    var left = Math.Floor(dirty.Left * 2) / 2; var top = Math.Floor(dirty.Top * 2) / 2;
                    damage = new Rect(left, top, Math.Ceiling(dirty.Right * 2) / 2 - left, Math.Ceiling(dirty.Bottom * 2) / 2 - top);
                }
                native.Save();
                try { if (damage is { } clip) { native.Rectangle(clip.X, clip.Y, clip.Width, clip.Height); native.Clip(); } Paint(damage); }
                finally { native.Restore(); }
                if (i >= 0)
                {
                    times[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                    allocated += GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
                    if (damage is null) full++;
                    area += damage is { } rect ? rect.Width * rect.Height : 1100d * 1400;
                }
            }
            RenderPerformanceDiagnostics.Sink = previousSink;
            pixels.Flush(); var clipped = pixels.Data; Paint(); pixels.Flush();
            CollectionAssert.AreEqual(clipped, pixels.Data, "Scrolling damage must reproduce the full sample, including fixed headers, controls and surrounding content.");
            Array.Sort(times);
            TestContext.WriteLine($"DataGrid scroll, negotiated damage, 2x Cairo, 1100x1400 DIP, profiler={diagnostics}: mean={times.Average():F2}ms p95={times[56]:F2}ms; managed={allocated / times.Length}B/frame; area={area / times.Length / (1100d * 1400):P2}; full fallbacks={full}; offset={presenter.VerticalOffset:F1}.");
            foreach (var pair in stages.OrderByDescending(pair => pair.Value).Take(14)) TestContext.WriteLine($"{pair.Key}: {pair.Value / (times.Length + 12):F2}ms/frame (inclusive, with warmup).");
            foreach (var pair in fallbacks.OrderByDescending(pair => pair.Value).Take(4)) TestContext.WriteLine($"Full repair: {pair.Key}; count={pair.Value} (with warmup).");
            Assert.IsTrue(presenter.VerticalOffset > 100);
            Assert.AreEqual(new Size(1100, 1400), scene.LayoutRect.Size);
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }

    [TestMethod, TestCategory("Performance")]
    public void RadioHoverAndKeyboardFocusStayLocalAtNormalHighDpiViewport()
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 2200, 2800, 2, 2, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, 2200, 2800);
        using var native = new Cairo.Context(pixels); native.Scale(2, 2);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(5, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var number = 0;
        void Paint(Rect? damage = null) => renderer.Render(new(++number, TimeSpan.Zero, TimeSpan.Zero, damage));
        var previousSink = RenderPerformanceDiagnostics.Sink;
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize)); scene.OnGotFocus(EventArgs.Empty); Paint(); Paint(); Paint();
            // The Radio page uses RadioGroups; keyboard focus moves between options with the arrow keys.
            var group = Descendants(page).OfType<DrawingRadioGroup>().First(g => g.AutomationName == "普通单选");
            var groupBounds = DrawingSemanticTree.GetBounds(scene, group)!.Value;
            var radios = new List<DrawingRadioGroupItem>();
            for (var y = groupBounds.Top + 2; y < groupBounds.Bottom; y += 4)
                for (var x = groupBounds.Left + 2; x < groupBounds.Right; x += 4)
                    for (var hit = scene.HitTest(new Point(x, y)); hit is not null; hit = hit.VisualParent)
                        if (hit is DrawingRadioGroupItem { IsEnabled: true } item) { if (!radios.Contains(item)) radios.Add(item); break; }
            Assert.IsGreaterThanOrEqualTo(2, radios.Count);
            Assert.IsTrue(group.Focus());
            var fullReasons = new List<string>();
            RenderPerformanceDiagnostics.Sink = (stage, subject, _) => { if (stage == "Scene.Damage.Full") fullReasons.Add(subject); };
            Paint(); Paint();
            // Crossing between two options only changes their ink. The keyboard case
            // below also changes every group bound to the selected value and its status text.
            foreach (var radio in radios.Take(2))
            {
                var bounds = DrawingSemanticTree.GetBounds(scene, radio)!.Value;
                scene.OnPointerMoved(new(Input.PointerPhase.Moved, Input.PointerDeviceType.Mouse)
                    { X = bounds.X + 6, Y = bounds.Y + bounds.Height / 2 });
                if (radio == radios[1])
                {
                    Assert.IsNotNull(scene.PendingDamage);
                    var hover = scene.PendingDamage.Value;
                    Assert.IsLessThanOrEqualTo(groupBounds.Width + 2, hover.Width);
                    Assert.IsLessThanOrEqualTo(groupBounds.Height + 2, hover.Height);
                }
                Paint();
            }
            var partial = new double[40]; var complete = new double[40]; double totalArea = 0;
            for (var i = 0; i < partial.Length; i++)
            {
                var start = Stopwatch.GetTimestamp();
                var choice = radios[i % 2];
                scene.OnKeyDown(new(i % 2 == 0 ? Input.Key.Left : Input.Key.Right));
                var rect = DrawingSemanticTree.GetBounds(scene, choice)!.Value;
                scene.OnPointerMoved(new(Input.PointerPhase.Moved, Input.PointerDeviceType.Mouse)
                    { X = rect.X + 6, Y = rect.Y + rect.Height / 2 });
                Assert.IsNotNull(scene.PendingDamage, "Focus and radio hover must retain bounded damage: " + string.Join("; ", fullReasons.Distinct()));
                var dirty = scene.PendingDamage!.Value;
                var left = Math.Floor(dirty.Left * 2) / 2; var top = Math.Floor(dirty.Top * 2) / 2;
                dirty = new Rect(left, top, Math.Ceiling(dirty.Right * 2) / 2 - left, Math.Ceiling(dirty.Bottom * 2) / 2 - top);
                totalArea += dirty.Width * dirty.Height;
                native.Save();
                try { native.Rectangle(dirty.X, dirty.Y, dirty.Width, dirty.Height); native.Clip(); Paint(dirty); }
                finally { native.Restore(); }
                partial[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                pixels.Flush(); var clipped = pixels.Data;
                start = Stopwatch.GetTimestamp(); Paint(); complete[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                pixels.Flush(); CollectionAssert.AreEqual(clipped, pixels.Data, "Radio/focus repaint must match all full-frame pixels.");
            }
            Array.Sort(partial); Array.Sort(complete);
            TestContext.WriteLine($"Radio gallery 5, Cairo 2x, 1100x1400 DIP: focus/hover + partial mean={partial.Average():F2}ms p95={partial[37]:F2}ms; full repaint mean={complete.Average():F2}ms p95={complete[37]:F2}ms; area={totalArea / partial.Length / (1100d * 1400):P2}; full fallbacks=0.");
            Assert.IsLessThan(partial.Length * 1100d * 1400, totalArea, "A finite rectangle covering the entire surface is still a full repaint.");
            Assert.AreEqual(new Size(1100, 1400), scene.LayoutRect.Size);
        }
        finally { RenderPerformanceDiagnostics.Sink = previousSink; renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }

    [TestMethod]
    [DataRow(36, 1, true), DataRow(36, 2, true), DataRow(46, 2, true)]
    [DataRow(36, 2, false), DataRow(46, 2, false)]
    [TestCategory("Performance")]
    public void ContinuousScrollAtNormalHighDpiViewport(int category, int scale, bool diagnostics)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels); native.Scale(scale, scale);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(category, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var number = 0;
        void Paint() => renderer.Render(new(++number, TimeSpan.FromMilliseconds(number * 16), TimeSpan.FromMilliseconds(16)));
        var previous = RenderPerformanceDiagnostics.Sink;
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize));
            Paint(); Paint();
            var table = Descendants(page).OfType<DrawingDataGrid>().FirstOrDefault();
            var part = table?.TemplateNameScope?.Find<DrawingDataGridPresenter>("PART_DataGridPresenter");
            Assert.IsTrue(category != 36 || part is not null);
            void Scroll()
            {
                if (table is not null)
                {
                    var bounds = DrawingSemanticTree.GetBounds(scene, part!)!.Value;
                    for (var input = 0; input < 3; input++)
                        scene.OnPointerWheelChanged(new(Input.PointerPhase.WheelChanged, Input.PointerDeviceType.Mouse)
                        { X = bounds.X + 120, Y = bounds.Y + table.ActualColumnHeaderHeight + 12, DeltaY = -8 });
                }
                else viewport.ScrollBy(12);
            }
            for (var i = 0; i < 12; i++) { Scroll(); Paint(); }
            var samples = new double[60];
            var stages = new Dictionary<string, double>();
            RenderPerformanceDiagnostics.Sink = diagnostics ? (stage, _, elapsed) =>
            { stages.TryGetValue(stage, out var value); stages[stage] = value + elapsed.TotalMilliseconds; } : null;
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < samples.Length; i++)
            {
                var start = Stopwatch.GetTimestamp(); Scroll(); Paint();
                samples[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            RenderPerformanceDiagnostics.Sink = previous;
            Array.Sort(samples);
            TestContext.WriteLine($"Continuous gallery {category}, {scale}x Cairo, 1100x1400 DIP, profiler={diagnostics}: input+full frame mean={samples.Average():F2}ms p95={samples[56]:F2}ms; managed={allocated / samples.Length}B/frame; offset={part?.VerticalOffset ?? viewport.VerticalOffset:F1}.");
            foreach (var pair in stages.OrderByDescending(pair => pair.Value).Take(16))
                TestContext.WriteLine($"{pair.Key}: {pair.Value / samples.Length:F2}ms/frame (inclusive).");
            Assert.IsTrue((part?.VerticalOffset ?? viewport.VerticalOffset) > 100, "The complete sample must really scroll.");
            Assert.AreEqual(new Size(1100, 1400), scene.LayoutRect.Size);
        }
        finally { RenderPerformanceDiagnostics.Sink = previous; renderer.Detach(); page.Dispose(); viewport.Content = null; }
    }

    [TestMethod]
    [DataRow(false), DataRow(true)]
    public void NativeBufferRepairExpandsSceneCulling(bool fullRepair)
    {
        var info = new RenderSurfaceInfo(new Size(200, 80), 400, 160, 2, 2, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, 400, 160);
        using var native = new Cairo.Context(pixels); native.Scale(2, 2);
        using var scene = new DrawingScene(null) { Background = Brushes.White };
        using var canvas = new DrawingCanvas();
        using var left = new DrawingRectangle { Width = 20, Height = 20, Fill = Brushes.Blue };
        using var right = new DrawingRectangle { Width = 30, Height = 30, Fill = Brushes.Red };
        DrawingCanvas.SetLeft(left, 10); DrawingCanvas.SetTop(left, 10);
        DrawingCanvas.SetLeft(right, 140); DrawingCanvas.SetTop(right, 20);
        scene.Children.Add(canvas); canvas.Children.Add(left); canvas.Children.Add(right);
        var surface = new Surface(native, info);
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            // Simulate acquiring a recycled native buffer whose lost pixels extend beyond
            // the original small request. Android reports this only after LockCanvas.
            native.Save(); native.Operator = Cairo.Operator.Clear; native.Paint(); native.Restore();
            surface.RepairsDamage = true;
            surface.RepaintBounds = fullRepair ? null : new Rect(info.LogicalSize);
            left.Fill = Brushes.Green;
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero, new Rect(10, 10, 20, 20)));
            pixels.Flush(); var repaired = pixels.Data;
            renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
            pixels.Flush(); CollectionAssert.AreEqual(repaired, pixels.Data,
                "The right-hand object lies outside requested damage but inside native buffer repair.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    [DataRow(36, 1), DataRow(36, 2), DataRow(46, 1), DataRow(46, 2), DataRow(57, 2)]
    public void ProfileCompleteSoftwareGalleryAtNormalViewport(int category, int scale)
    {
        var info = new RenderSurfaceInfo(new Size(1100, 1400), 1100 * scale, 1400 * scale, scale, scale, 1);
        using var pixels = new Cairo.ImageSurface(Cairo.Format.Argb32, info.PixelWidth, info.PixelHeight);
        using var native = new Cairo.Context(pixels); native.Scale(scale, scale);
        using var scene = new DrawingScene(new RenderSampleApp()) { Background = Brushes.White };
        using var viewport = new DrawingScrollViewer();
        using var page = new RenderSampleGalleryPage(category, _ => { });
        page.MinHeight = page.PageHeight; page.MinWidth = page.MinimumPageWidth;
        scene.Children.Add(viewport); viewport.Content = page;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(native, info)); renderer.Resize(info); scene.OnLoaded();
        var frame = 0;
        void Paint() => renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.FromMilliseconds(16)));
        var previous = RenderPerformanceDiagnostics.Sink;
        try
        {
            viewport.Arrange(new Rect(info.LogicalSize));
            for (var i = 0; i < 8; i++) Paint();
            Assert.AreEqual(1100d, scene.LayoutRect.Width); Assert.AreEqual(1400d, scene.LayoutRect.Height);
            var timings = new double[40]; var stages = new Dictionary<string, (double Milliseconds, int Calls)>();
            var fullReasons = new HashSet<string>();
            RenderPerformanceDiagnostics.Sink = (stage, subject, elapsed) =>
            {
                stages.TryGetValue(stage, out var value); stages[stage] = (value.Milliseconds + elapsed.TotalMilliseconds, value.Calls + 1);
                if (stage == "Scene.Damage.Full") fullReasons.Add(subject);
            };
            var allocated = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < timings.Length; i++)
            { var start = Stopwatch.GetTimestamp(); Paint(); timings[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
            allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
            RenderPerformanceDiagnostics.Sink = previous;
            Array.Sort(timings);
            TestContext.WriteLine($"Gallery {category}, Cairo {scale}x, logical 1100x1400, physical {info.PixelWidth}x{info.PixelHeight}; full frames avg={timings.Average():F2}ms p50={timings[20]:F2}ms p95={timings[37]:F2}ms allocated={allocated / timings.Length}B/frame.");
            foreach (var pair in stages.OrderByDescending(pair => pair.Value.Milliseconds).Take(12))
                TestContext.WriteLine($"{pair.Key}: {pair.Value.Milliseconds / timings.Length:F2}ms/frame, {pair.Value.Calls / (double)timings.Length:F1} calls/frame (inclusive).");
            foreach (var reason in fullReasons) TestContext.WriteLine("Full fallback: " + reason);
            var button = Descendants(page).OfType<DrawingButton>().FirstOrDefault(value => value.IsVisible && value.LayoutRect.Width > 0);
            Assert.IsNotNull(button, "The actual gallery must exercise a visible control update.");
            if (button is not null)
            {
                var fullUpdate = new double[40];
                var fullBytes = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < fullUpdate.Length; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    button.Background = i % 2 == 0 ? Brushes.Gold : Brushes.Green;
                    renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.Zero));
                    fullUpdate[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                fullBytes = GC.GetAllocatedBytesForCurrentThread() - fullBytes;
                Array.Sort(fullUpdate);
                TestContext.WriteLine($"Same button brush change + forced complete frame (no profiler): avg={fullUpdate.Average():F2}ms p95={fullUpdate[37]:F2}ms allocated={fullBytes / fullUpdate.Length}B/frame.");
                var partial = new double[40]; double area = 0; var full = 0;
                allocated = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < partial.Length; i++)
                {
                    var start = Stopwatch.GetTimestamp();
                    button.Background = i % 2 == 0 ? Brushes.Gold : Brushes.Green;
                    var damage = scene.PendingDamage;
                    // Native damage hosts invalidate whole physical pixels, not fractional AA clips.
                    if (damage is { } dirty)
                    {
                        var left = Math.Floor(dirty.Left * scale) / scale; var top = Math.Floor(dirty.Top * scale) / scale;
                        damage = new Rect(left, top, Math.Ceiling(dirty.Right * scale) / scale - left,
                            Math.Ceiling(dirty.Bottom * scale) / scale - top);
                    }
                    if (damage is { } bounds) area += bounds.Width * bounds.Height;
                    else { full++; area += 1100d * 1400; }
                    native.Save();
                    try
                    {
                        if (damage is { } clip) { native.Rectangle(clip.X, clip.Y, clip.Width, clip.Height); native.Clip(); }
                        renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.Zero, damage));
                    }
                    finally { native.Restore(); }
                    partial[i] = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                }
                allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
                Array.Sort(partial);
                TestContext.WriteLine($"Button brush change + damage-clipped frame: avg={partial.Average():F2}ms p95={partial[37]:F2}ms allocated={allocated / partial.Length}B/frame; area={area / partial.Length / (1100d * 1400):P2}, full fallbacks={full}.");
                pixels.Flush(); var clipped = pixels.Data;
                renderer.Render(new(++frame, TimeSpan.FromMilliseconds(frame * 16), TimeSpan.Zero));
                pixels.Flush(); CollectionAssert.AreEqual(clipped, pixels.Data, "Partial presentation must match a subsequent complete redraw pixel for pixel.");
                if (category is 36 or 46) Assert.AreEqual(0, full, "Known template and editor parts must not force every update to repaint the full viewport.");
            }
            Assert.AreEqual(Cairo.Status.Success, native.Status);
        }
        finally
        {
            RenderPerformanceDiagnostics.Sink = previous; renderer.Detach();
            page.Dispose(); viewport.Content = null;
        }
    }

    private static IEnumerable<IDrawingElement> Descendants(IDrawingElement element)
    {
        yield return element;
        if (element is IDrawingContainer container)
            foreach (var child in container.Children)
                foreach (var descendant in Descendants(child)) yield return descendant;
    }

    private sealed class Surface(Cairo.Context native, RenderSurfaceInfo info) : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly object _layouts = new();
        public bool RepairsDamage { get; set; }
        public Rect? RepaintBounds { get; set; }
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info => info;
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw()
        {
            var session = new GtkDrawingSession(native, info, _layouts, () => { });
            return RepairsDamage ? new RepairSession(session, RepaintBounds) : session;
        }
        private sealed class RepairSession(IDrawingSession session, Rect? bounds) : IDrawingSession, IDrawingSessionDamage
        {
            public Rect? RepaintBounds => bounds;
            public IDrawingContext Context => session.Context;
            public void Dispose() => session.Dispose();
        }
    }
}
