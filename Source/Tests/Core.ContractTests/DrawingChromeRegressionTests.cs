using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.GTK4.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingChromeRegressionTests
{
    [TestMethod]
    public void BorderClipSwitchControlsPixelsAndHitsOutsideItsRect()
    {
        using var scene = new DrawingScene();
        using var canvas = new DrawingCanvas(); scene.Children.Add(canvas);
        using var child = new DrawingRectangle { Width = 150, Height = 120, Fill = Brushes.Red };
        using var content = new DrawingCanvas { ClipToBounds = false }; content.Children.Add(child);
        using var border = new DrawingBorder { Width = 100, Height = 80, CornerRadius = new CornerRadius(24), Child = content };
        canvas.Children.Add(border);
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(200, 150));
        var pixels = scene.RenderToImage(backend, options).CopyRgba32Pixels();
        Assert.AreEqual((byte)0, pixels[(20 * 200 + 125) * 4 + 3]);
        Assert.AreEqual((byte)0, pixels[(1 * 200 + 1) * 4 + 3]);
        Assert.AreNotSame(child, scene.HitTest(new Point(125, 20)));
        Assert.AreNotSame(child, scene.HitTest(new Point(1, 1)));
        border.ClipToBounds = false;
        pixels = scene.RenderToImage(backend, options).CopyRgba32Pixels();
        Assert.AreEqual((byte)255, pixels[(20 * 200 + 125) * 4 + 3]);
        Assert.AreEqual((byte)255, pixels[(1 * 200 + 1) * 4 + 3]);
        Assert.AreSame(child, scene.HitTest(new Point(125, 20)));
        Assert.AreSame(child, scene.HitTest(new Point(1, 1)));
    }
    [TestMethod]
    public void RoundedBoundsClipPaintAndHitTestingAndOverflowUseOneSwitch()
    {
        using var scene = new DrawingScene();
        using var child = new DrawingBorder { Background = new SolidColorBrush(Colors.Red) };
        using var border = new DrawingBorder { Width = 100, Height = 100, CornerRadius = new CornerRadius(30), Child = child };
        scene.Children.Add(border);
        var backend = TestSnapshots.Create(); var options = new DrawingSnapshotOptions(new Size(100, 100));
        var image = scene.RenderToImage(backend, options); var pixels = image.CopyRgba32Pixels();
        Assert.AreEqual((byte)0, pixels[(1 * 100 + 1) * 4 + 3]); Assert.AreEqual((byte)255, pixels[(50 * 100 + 50) * 4 + 3]);
        Assert.IsFalse(border.ContainsClipPoint(new(1, 1))); Assert.IsTrue(border.ContainsClipPoint(new(50, 50)));
        border.ClipToBounds = false; image = scene.RenderToImage(backend, options); pixels = image.CopyRgba32Pixels();
        Assert.AreEqual((byte)255, pixels[(1 * 100 + 1) * 4 + 3]); Assert.IsTrue(border.ContainsClipPoint(new(1, 1)));
        border.ClipToBounds = true; border.CornerRadius = CornerRadius.Zero;
        Assert.IsTrue(border.ContainsClipPoint(new(1, 1)));
        border.CornerRadius = new CornerRadius(30); border.Width = 200; border.Arrange(new(0, 0, 200, 100));
        Assert.IsTrue(border.ContainsClipPoint(new(150, 50))); Assert.IsFalse(border.ContainsClipPoint(new(1, 1)));
        border.Clip = DrawingGeometry.Parse("M0 0H20V100H0Z");
        Assert.IsFalse(border.ContainsClipPoint(new(150, 50)));
    }
    [TestMethod]
    public void NotificationWrappedTextAndCloseGlyphHaveForegroundAndUsableSpace()
    {
        using var scene = new DrawingScene { IsReducedMotionPreferred = true };
        using var theme = AntDesignStyles.Attach(scene); using var anchor = new DrawingButton(); scene.Children.Add(anchor);
        scene.Arrange(new(0, 0, 800, 600)); scene.OnLoaded();
        var pixels = TestSnapshots.Capture(800, 3 * 600, context =>
        {
            var renderer = scene.CreateRenderer(); var surface = new TestSurface(context);
            renderer.Attach(surface); renderer.Resize(surface.Info);
            var brush = new SolidColorBrush(Colors.Purple);
            using var notice = new DrawingNotification { Title = "标题", Content = new string('W', 150), Duration = TimeSpan.Zero, Foreground = brush };
            try
            {
                Assert.IsTrue(notice.Show(anchor));
                var band = 0;
                void Render()
                {
                    using var save = context.Save();
                    context.ConcatTransform(DrawingTransform.Translation(0, 600 * band));
                    context.ClipRectangle(new Rect(0, 0, 800, 600));
                    renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                }
                Render(); Render();
                var texts = Descendants(notice).OfType<DrawingTextBlock>().ToArray();
                var body = texts.FirstOrDefault(text => text.Text == notice.Content as string);
                Assert.IsNotNull(body, string.Join(" | ", texts.Select(text => text.Text)));
                Assert.AreSame(brush, body.Foreground); Assert.IsTrue(body.LayoutRect.Width > 0); Assert.IsTrue(body.LayoutRect.Height > 28);
                var close = texts.FirstOrDefault(text => text.Text == "×");
                Assert.IsNotNull(close, string.Join(" | ", Descendants(notice).OfType<DrawingElement>().Select(node => $"{node.GetType().Name}: {(node is DrawingTextBlock label ? label.Text : node is DrawingButton button ? button.Content : null)}")));
                Assert.IsNotNull(close.Foreground); Assert.IsTrue(close.LayoutRect.Width > 0);
                scene.RequestedThemeVariant = ThemeVariant.Dark; Render(); Assert.AreSame(brush, body.Foreground);
                notice.ClearValue(DrawingContentControl.ForegroundProperty);
                foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
                {
                    band++;
                    scene.RequestedThemeVariant = variant; Render(); Render();
                    Assert.IsNotNull(body.Foreground); Assert.AreSame(notice.Foreground, body.Foreground);
                }
                Descendants(notice).OfType<DrawingButton>().Single(button => Equals(button.Content, "×")).OnClick();
                Assert.IsFalse(notice.IsOpen);
            }
            finally { renderer.Detach(); }
        }).CopyRgba32Pixels();
        var directory = Path.Combine(AppContext.BaseDirectory, "validation", "box-filter-chrome");
        Directory.CreateDirectory(directory);
        const int bytes = 800 * 600 * 4;
        void Write(int band, string name) => File.WriteAllBytes(Path.Combine(directory, name),
            DrawingImage.FromRgba32(800, 600, pixels[(band * bytes)..((band + 1) * bytes)]).EncodePng());
        Write(0, "notification-dark.png");
        Write(1, $"notification-default-{ThemeVariant.Light}.png");
        Write(2, $"notification-default-{ThemeVariant.Dark}.png");
    }
    [TestMethod]
    public void NativeSignalsQueueCoalesceAndRetireWithoutRunningOnFinalizerThread()
    {
        var work = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        using var gate = new Gtk4UiCallbackGate(Environment.CurrentManagedThreadId, work.Enqueue);
        var calls = 0; Action callback = () => calls++;
        var uiThread = Environment.CurrentManagedThreadId;
        void OnWorker(Action action) => DrawingUiThreadTest.Run(_ => {
            Assert.AreNotEqual(uiThread, Environment.CurrentManagedThreadId);
            action(); return Task.CompletedTask;
        }).GetAwaiter().GetResult();
        OnWorker(() => { for (var i = 0; i < 100; i++) gate.Run(callback); });
        Assert.AreEqual(0, calls); Assert.AreEqual(1, work.Count); Assert.IsTrue(work.TryDequeue(out var drain)); drain(); Assert.AreEqual(1, calls);
        OnWorker(() => gate.Run(callback)); gate.Dispose();
        Assert.IsTrue(work.TryDequeue(out drain)); drain(); OnWorker(() => gate.Run(callback));
        Assert.AreEqual(1, calls); Assert.AreEqual(0, work.Count);
    }
    internal static IEnumerable<IDrawingElement> Descendants(IDrawingElement root)
    {
        var seen = new HashSet<IDrawingElement>(); var queue = new Queue<IDrawingElement>(); queue.Enqueue(root);
        while (queue.Count > 0) { var item = queue.Dequeue(); if (!seen.Add(item)) continue; yield return item; if (item is DrawingTemplatedControl { TemplateRoot: { } template }) queue.Enqueue(template); if (item is IDrawingContainer container) foreach(var child in container.Children) queue.Enqueue(child); foreach(var child in item.LogicalChildren) queue.Enqueue(child); }
    }
    private sealed class TestSurface(IDrawingContext drawing) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info {get;} = new(new Size(800,600),800,600,1,1,1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature;
        public IDrawingSession BeginDraw() => new Session(drawing);
        private sealed class Session(IDrawingContext context) : IDrawingSession {public IDrawingContext Context => context; public void Dispose() { } }
    }
}
