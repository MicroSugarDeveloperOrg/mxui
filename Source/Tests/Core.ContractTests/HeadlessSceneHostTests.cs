using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Headless;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class HeadlessSceneHostTests
{
    [TestMethod]
    public void FramesAcceptEveryDrawingCapabilityThatControlsRequire()
    {
        using var scene = new DrawingScene();
        var painter = new CapabilityPainter { Effects = new DrawingEffectChain(new InvertEffect()) };
        scene.Content = painter;
        using var host = new HeadlessSceneHost(scene, new Size(100, 40));
        painter.InvalidateVisual();
        host.RunFrame();
        Assert.IsTrue(painter.Painted);
    }

    private sealed class InvertEffect : DrawingPixelEffect
    {
        protected override void Process(DrawingPixelEffectContext context) => Assert.Fail("Layout frames have no pixels.");
    }

    // The calls that controls make when a backend without the capability is an error. SVG and Lottie live in mxui-extensions.
    private sealed class CapabilityPainter : DrawingControl
    {
        internal bool Painted { get; private set; }
        protected override void OnDraw(IDrawingContext context)
        {
            var bounds = new Rect(0, 0, 100, 40);
            var path = DrawingRoundedRectangle.GetPath(bounds, new CornerRadius(4));
            var brush = new LinearGradientBrush(Colors.Red, Colors.Blue);
            var stroke = new DrawingStrokeStyle(2);
            var brushes = (IBrushDrawingContext)context;
            brushes.FillRectangle(bounds, brush);
            brushes.FillPath(path, bounds, brush);
            var layers = (IBlendLayerDrawingContext)context;
            foreach (var mode in Enum.GetValues<DrawingBlendMode>())
            {
                Assert.IsTrue(layers.SupportsBlendMode(mode));
                using var layer = layers.PushBlendLayer(.5, mode, bounds, 1024);
            }
            ((IStyledStrokeDrawingContext)context).StrokePath(path, Colors.Red, stroke);
            var text = (ITextStrokeDrawingContext)context;
            using var layout = text.CreateTextLayout(new TextLayoutRequest("text", new MicroSugar.Mxui.Typography.FontDescriptor(), new Size(100, 40), TextLayoutWrapping.NoWrap));
            text.StrokeTextLayout(layout, new Point(0, 0), Colors.Red, stroke);
            Painted = true;
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AnimationsCompleteOnTheMountingThreadWithAWorkerContext(bool application)
    {
        var previous = SynchronizationContext.Current;
        var context = new WorkerContext();
        SynchronizationContext.SetSynchronizationContext(context);
        try
        {
            App? app = null;
            if (application) (app = new App()).AttachDispatcherProvider(new SynchronizationContextDispatcher());
            using var scene = new DrawingScene(app);
            using var theme = AntDesignStyles.Attach(scene);
            using var manager = new DrawingNotificationManager { MaxItems = 1 };
            scene.Content = manager;
            using var host = new HeadlessSceneHost(scene, new Size(800, 600));
            var closed = 0;
            manager.Show("1", onClose: () => { Assert.AreEqual(context.Owner, Environment.CurrentManagedThreadId); closed++; });
            manager.Show("2");
            host.Advance(TimeSpan.FromMilliseconds(400));
            Assert.AreEqual(1, closed);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }

    // Runs a posted callback on another thread before Post returns, the earliest a worker can take it.
    private sealed class WorkerContext : SynchronizationContext
    {
        internal int Owner { get; } = Environment.CurrentManagedThreadId;
        public override void Post(SendOrPostCallback callback, object? state)
        {
            var worker = new Thread(() => callback(state));
            worker.Start();
            worker.Join();
        }
    }

    [TestMethod]
    public void C184TextInputKeepsCompositionAndFocusAcrossCapture()
    {
        using var scene = new DrawingScene();
        var box = new DrawingTextBox { Text = "before" };
        scene.Content = box;
        using var host = new HeadlessSceneHost(scene, new Size(240, 40));
        host.Click(box);
        if (KeyboardConventions.Current == KeyboardConvention.Apple) host.KeyPress(Key.Right, ModifierKeys.Cmd);
        else host.KeyPress(Key.End);
        Assert.AreSame(box, scene.FocusedElement);
        scene.OnTextComposition(new TextCompositionEventArgs("拼"));
        Assert.AreEqual("before", box.Text);
        Assert.AreEqual("拼", box.CompositionText);
        host.KeyTextInput("中文");
        Assert.AreEqual("before中文", box.Text);
        Assert.AreEqual(string.Empty, box.CompositionText);
        scene.OnTextComposition(new TextCompositionEventArgs(string.Empty));
        Assert.AreEqual("before中文", box.Text);
        host.Scale = 2;
        var image = host.CaptureFrame(TestSnapshots.Create());
        Assert.AreEqual(480, image.PixelWidth);
        Assert.AreSame(box, scene.FocusedElement);
        host.KeyTextInput("!");
        Assert.AreEqual("before中文!", box.Text);
    }

    [TestMethod]
    public void NativeTextInputHasAPlaceFromTheMomentOfFocusAndWhileTheCaretBlinks()
    {
        // the platform's editor takes the focus when the scene has a caret. Waiting for the first paint loses keys.
        using var scene = new DrawingScene();
        var box = new DrawingTextBox { Text = "text", CaretIndex = 4, Padding = new Thickness(5, 3, 5, 3), CaretBlinkInterval = TimeSpan.FromMilliseconds(200) };
        using var theme = AntDesignStyles.Attach(scene);
        scene.Content = box;
        scene.Arrange(new Rect(0, 0, 240, 60)); scene.OnLoaded();
        Assert.IsNull(scene.CaretBounds);
        scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(box.Focus());
        Assert.IsNull(box.CaretBounds); Assert.IsNotNull(scene.CaretBounds, "Before the first focused paint.");
        scene.OnUnloaded();
        using var host = new HeadlessSceneHost(scene, new Size(240, 60));
        host.RunFrame(); Assert.IsTrue(box.IsFocused);
        var measured = scene.CaretBounds; Assert.IsNotNull(measured); Assert.IsGreaterThan(20, measured.Value.X);
        var hidden = false;
        for (var i = 0; i < 40; i++)
        {
            host.RunFrame();
            Assert.AreEqual(measured, scene.CaretBounds, $"frame {i}");
            hidden |= box.PaintsNoCaret;
        }
        Assert.IsTrue(hidden, "The caret blinked.");
        scene.OnLostFocus(EventArgs.Empty); Assert.IsNull(scene.CaretBounds);
    }

    [TestMethod]
    public void TheExampleOfTheReadmeWorks()
    {
        // Source/Core/Mxui.Headless/README.md
        var box = new DrawingTextBox();
        using var scene = new DrawingScene { Content = box };
        using var host = new HeadlessSceneHost(scene, new Size(400, 300));

        host.Click(box);
        host.KeyTextInput("你好");
        host.Advance(TimeSpan.FromMilliseconds(300));
        Assert.IsFalse(host.HasPendingFrame);
        Assert.AreEqual("你好", box.Text);
    }

    [TestMethod]
    public void TouchHoldingCompletesOnReleaseWithoutSleeping()
    {
        using var scene = new DrawingScene();
        var target = new DrawingButton { Content = "Hold" };
        scene.Content = target;
        var states = new List<HoldingState>();
        target.Holding += (_, args) => states.Add(args.HoldingState);
        using var host = new HeadlessSceneHost(scene, new Size(200, 100));
        host.TouchDown(new Point(10, 10), 5);
        host.Advance(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(0, states.Count);
        host.Advance(TimeSpan.FromMilliseconds(150));
        CollectionAssert.AreEqual(new[] { HoldingState.Started }, states);
        host.TouchUp(new Point(10, 10), 5);
        CollectionAssert.AreEqual(new[] { HoldingState.Started, HoldingState.Completed }, states);
        Assert.AreEqual(TimeSpan.FromMilliseconds(650), host.Time);
    }

    [TestMethod]
    public void C202ClippedAnimationOnlyRequestsContinuation()
    {
        using var scene = new DrawingScene();
        var clip = new DrawingCanvas { ClipToBounds = true };
        var part = new DrawingBorder { Width = 40, Height = 20, Background = Brushes.Blue };
        DrawingCanvas.SetLeft(part, 2000);
        clip.Children.Add(part);
        scene.Content = clip;
        using var host = new HeadlessSceneHost(scene, new Size(640, 400), 2);
        using var animation = scene.Animations.Start(part, DrawingElement.OpacityProperty,
            new DrawingDoubleTimeline(1, 0, TimeSpan.FromSeconds(4)));
        host.RunFrame();
        host.RunFrame();
        Assert.IsTrue(host.HasPendingFrame);
        Assert.IsFalse(scene.HasPendingDamage);
        Assert.AreEqual(default(Rect), host.LastDamage);
    }

    [TestMethod]
    public void SemanticClickHitsOnceAndSceneCanBeRemounted()
    {
        using var scene = new DrawingScene();
        var button = new DrawingButton { Content = "Save" };
        scene.Content = button;
        var clicks = 0;
        button.Click += (_, _) => clicks++;
        using (var host = new HeadlessSceneHost(scene, new Size(200, 100)))
        {
            host.Click(host.Find("Save", DrawingSemanticRole.Button));
            Assert.AreEqual(1, clicks);
            Assert.ThrowsExactly<InvalidOperationException>(() => host.Find("Missing"));
        }
        Assert.IsFalse(scene.IsDisposed);
        using var next = new HeadlessSceneHost(scene, new Size(300, 100));
        next.Size = new Size(400, 200);
        Assert.AreEqual(400d, scene.LayoutRect.Width);
        Assert.AreEqual(TimeSpan.Zero, next.Time);
    }

    [TestMethod]
    public void IdleFramesAreEmptyAndAnObscuredButtonCannotReceiveClicks()
    {
        using var scene = new DrawingScene();
        var back = new DrawingButton { Content = "Same" };
        var front = new DrawingButton { Content = "Same" };
        scene.Children.Add(back);
        scene.Children.Add(front);
        using var host = new HeadlessSceneHost(scene, new Size(320, 80));
        host.RunFrame();
        host.RunFrame();
        Assert.AreEqual(default(Rect), host.LastDamage);
        Assert.IsFalse(host.HasPendingFrame);
        Assert.ThrowsExactly<InvalidOperationException>(() => host.Click(back));
        Assert.ThrowsExactly<InvalidOperationException>(() => host.Find("Same"));
    }

    [TestMethod]
    public void WheelPreservesBothAxesAndModifiers()
    {
        using var scene = new DrawingScene();
        var button = new DrawingButton { Content = "Wheel" };
        scene.Content = button;
        using var host = new HeadlessSceneHost(scene, new Size(320, 80));
        PointerEventArgs? received = null;
        button.PointerWheelChanged += (_, e) => received = e;
        host.MouseWheel(new Point(10, 10), 120, -240, ModifierKeys.Shift);
        Assert.IsNotNull(received);
        Assert.AreEqual(120d, received.DeltaY);
        Assert.AreEqual(-240d, received.DeltaX);
        Assert.AreEqual(ModifierKeys.Shift, received.Modifiers);
    }
}
