using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>An element moves from one page to its counterpart on the next.</summary>
[TestClass]
[DoNotParallelize]
public sealed class DrawingConnectedAnimationTests
{
    private static DrawingBorder Box(double x, double y, double width, double height, Brush brush, out DrawingCanvas page)
    {
        var box = new DrawingBorder { Width = width, Height = height, Background = brush };
        DrawingCanvas.SetLeft(box, x); DrawingCanvas.SetTop(box, y);
        page = new DrawingCanvas { ClipToBounds = true, Children = { box } };
        return box;
    }

    private static Color At(HeadlessSceneHost host, int x, int y)
    {
        var image = host.CaptureFrame(TestSnapshots.Create()); var pixels = image.CopyRgba32Pixels(); var i = (y * image.PixelWidth + x) * 4;
        return Color.FromArgb(pixels[i + 3], pixels[i], pixels[i + 1], pixels[i + 2]);
    }

    private static (DrawingScene Scene, HeadlessSceneHost Host, DrawingBorder Target, DrawingCanvas Page) Next(string key)
    {
        var scene = new DrawingScene();
        var source = Box(10, 10, 20, 20, Brushes.Red, out var first); scene.Content = first;
        var host = new HeadlessSceneHost(scene, new Size(200, 120)); host.RunFrame();
        DrawingConnectedAnimation.Prepare(key, source);
        var target = Box(100, 60, 80, 40, Brushes.Blue, out var page); scene.Content = page; host.RunFrame();
        return (scene, host, target, page);
    }

    [TestMethod]
    public void TheTargetFliesFromTheSourceToItsPlace()
    {
        var (scene, host, target, page) = Next("fly");
        using (scene) using (host)
        {
            var linear = new DrawingConnectedAnimationOptions { Duration = TimeSpan.FromMilliseconds(400), Easing = new Animations.QuadraticEasing(Animations.QuadraticEasingMode.Linear) };
            Assert.IsTrue(DrawingConnectedAnimation.TryStart("fly", target, linear));
            Assert.IsFalse(DrawingConnectedAnimation.TryStart("fly", target), "What was prepared is used once.");
            Assert.AreEqual(Colors.Blue, At(host, 20, 20), "It starts at the place of the source.");
            Assert.AreNotEqual(Colors.Blue, At(host, 140, 80), "It is not drawn at its own place at the same time.");
            Assert.AreSame(target, scene.HitTest(new Point(140, 80)), "Input uses the layout.");

            host.Advance(TimeSpan.FromMilliseconds(200));
            Assert.AreEqual(Colors.Blue, At(host, 80, 50)); Assert.AreNotEqual(Colors.Blue, At(host, 20, 20)); Assert.AreNotEqual(Colors.Blue, At(host, 170, 95));
            Assert.IsTrue(host.LastDamage is { } damage && damage.Width < 150, "Only the area of the movement is painted.");

            host.Advance(TimeSpan.FromMilliseconds(250));
            Assert.AreEqual(Colors.Blue, At(host, 140, 80)); Assert.AreEqual(1, scene.Children.Count);
            host.Advance(TimeSpan.FromMilliseconds(100)); Assert.IsFalse(host.HasPendingFrame);
        }
    }

    [TestMethod]
    public void ItStartsInTheSameCallThatShowsTheNextPage()
    {
        using var scene = new DrawingScene(); using var theme = MicroSugar.Mxui.DrawControls.Styles.AntDesignStyles.Attach(scene);
        var picture = new DrawingBorder { Width = 20, Height = 20, Background = Brushes.Red };
        var place = new DrawingBorder(); var large = new DrawingBorder { Width = 80, Height = 40, Background = Brushes.Blue, HorizontalAlignment = HorizontalAlignment.Left };
        var started = false;
        var button = new DrawingButton { Content = picture, Command = new Command(() =>
        {
            DrawingConnectedAnimation.Prepare("click", picture);
            place.Child = new DrawingSpace { Spacing = 10, Children = { new DrawingBorder { Width = 60, Height = 10 }, large } };
            started = DrawingConnectedAnimation.TryStart("click", large);
        }) };
        place.Child = button; scene.Content = new DrawingScrollViewer { Content = new DrawingStack { Children = { new DrawingBorder { Height = 30 }, place } } };
        using var host = new HeadlessSceneHost(scene, new Size(200, 120)); host.RunFrame();
        host.Click(button);
        Assert.IsTrue(started); Assert.AreEqual(2, scene.Children.Count);
        host.Advance(TimeSpan.FromSeconds(1)); Assert.AreEqual(1, scene.Children.Count);
    }

    [TestMethod]
    public void CoordinatedElementsComeAlongAndAppear()
    {
        var (scene, host, target, page) = Next("group");
        using (scene) using (host)
        {
            var title = new DrawingBorder { Width = 80, Height = 10, Background = Brushes.Green }; DrawingCanvas.SetLeft(title, 100); DrawingCanvas.SetTop(title, 104);
            page.Children.Add(title); host.RunFrame();
            Assert.IsTrue(DrawingConnectedAnimation.TryStart("group", target, new() { CoordinatedElements = [title] }));
            Assert.AreNotEqual(Colors.Green, At(host, 140, 109));
            host.Advance(TimeSpan.FromMilliseconds(400)); Assert.AreEqual(Colors.Green, At(host, 140, 109));
        }
    }

    [TestMethod]
    public void NothingStartsWithoutPreparationOrAVisibleTargetAndCancelShowsTheTarget()
    {
        var (scene, host, target, page) = Next("state");
        using (scene) using (host)
        {
            Assert.IsFalse(DrawingConnectedAnimation.TryStart("other", target));
            var detached = new DrawingBorder { Width = 10, Height = 10 };
            Assert.IsFalse(DrawingConnectedAnimation.TryStart("state", detached), "Not shown yet: what was prepared stays.");
            Assert.IsTrue(DrawingConnectedAnimation.TryStart("state", target)); host.RunFrame();
            DrawingConnectedAnimation.Cancel("state");
            Assert.AreEqual(Colors.Blue, At(host, 140, 80)); Assert.AreEqual(1, scene.Children.Count);

            long now = 0;
            using (new MxuiApplication.ClockScope(() => now))
            {
                DrawingConnectedAnimation.Prepare("late", target); now = 4 * System.Diagnostics.Stopwatch.Frequency;
                Assert.IsFalse(DrawingConnectedAnimation.TryStart("late", target), "It is good for three seconds.");
            }

            DrawingConnectedAnimation.Prepare("still", target); scene.AnimationsEnabled = false;
            Assert.IsFalse(DrawingConnectedAnimation.TryStart("still", target));
        }
    }

    [TestMethod]
    public void LeavingThePageEndsTheAnimation()
    {
        var (scene, host, target, _) = Next("leave");
        using (scene) using (host)
        {
            Assert.IsTrue(DrawingConnectedAnimation.TryStart("leave", target)); host.RunFrame();
            scene.Content = new DrawingCanvas(); host.RunFrame(); host.RunFrame();
            Assert.AreEqual(1, scene.Children.Count);
        }
    }

    /// <summary>A window that can take pictures, as every platform's drawing host does.</summary>
    private sealed class PictureSurface : IRenderSurface, IDrawingSurfaceFeature
    {
        private readonly IRenderSurfaceFeature _pictures = DrawingOffscreenRenderer.CreateBackdropFeature(TestSnapshots.Create());
        private IDrawingContext? _context;
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(200, 120), 200, 120, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => _pictures as T ?? this as T;
        public IDrawingSession BeginDraw() => new SnapshotSession(_context!);
        internal byte[] Paint(IRenderSurfaceRenderer renderer, double milliseconds) => TestSnapshots.Capture(200, 120, context =>
        {
            _context = context; context.FillRectangle(new Rect(0, 0, 200, 120), Colors.White);
            renderer.Render(new RenderFrame(1, TimeSpan.FromMilliseconds(milliseconds), TimeSpan.FromMilliseconds(16)));
        }).CopyRgba32Pixels();
    }

    [TestMethod]
    public void ThePictureOfTheSourceChangesIntoTheTargetWithoutTheBackground()
    {
        using var scene = new DrawingScene(); var surface = new PictureSurface();
        // The source is a red square on a yellow page: only the square may travel.
        var source = Box(10, 10, 20, 20, Brushes.Red, out var first); first.Background = Brushes.Yellow; source.CornerRadius = new CornerRadius(10); scene.Content = first;
        var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        scene.Arrange(new Rect(0, 0, 200, 120)); scene.OnLoaded(); surface.Paint(renderer, 0);
        DrawingConnectedAnimation.Prepare("picture", source);
        var target = Box(100, 60, 20, 20, Brushes.Blue, out var page); scene.Content = page; first.Dispose(); surface.Paint(renderer, 16);
        Assert.IsTrue(DrawingConnectedAnimation.TryStart("picture", target, new() { Duration = TimeSpan.FromSeconds(10) }), "The page of the source is gone.");
        var pixels = surface.Paint(renderer, 32);
        (byte, byte, byte) Pixel(int x, int y) { var at = (y * 200 + x) * 4; return (pixels[at], pixels[at + 1], pixels[at + 2]); }
        Assert.AreEqual((255, 0, 0), Pixel(20, 20), "First the source.");
        // The target already begins to appear.
        Assert.IsTrue(Pixel(11, 11) is { Item1: > 245, Item2: > 245, Item3: > 245 }, "Nothing of the page behind its round corner.");
        Assert.AreEqual((255, 255, 255), Pixel(110, 70));
        DrawingConnectedAnimation.Cancel("picture"); pixels = surface.Paint(renderer, 48);
        Assert.AreEqual((0, 0, 255), Pixel(110, 70)); Assert.AreEqual((255, 255, 255), Pixel(20, 20));
        renderer.Detach();
    }
}
