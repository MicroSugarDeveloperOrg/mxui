using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public partial class DrawingSceneContractTests
{
    [TestMethod]
    public void OffscreenUnclippedBorderCullsOnlyItsOwnChromeAndKeepsVisibleOverflow()
    {
        using var scene = Scene();
        using var border = new DrawingBorder { ClipToBounds = false, Background = new SolidColorBrush(Colors.Red) };
        using var child = new PaintProbe(Colors.Green);
        scene.Children.Add(border); border.Child = child;
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            border.Arrange(new Rect(0, 300, 40, 40)); child.Arrange(new Rect(0, -280, 20, 20));
            void Paint()
            {
                scene.InvalidateVisual(); surface.Context.FillColors.Clear();
                renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
                Assert.AreEqual(0, surface.Context.Depth);
            }
            Paint();
            CollectionAssert.AreEqual(new[] { Colors.Green }, surface.Context.FillColors,
                "An offscreen container must still visit a child transformed into the viewport.");
            border.RenderTransform = DrawingTransform.Translation(0, -280); Paint();
            CollectionAssert.Contains(surface.Context.FillColors, Colors.Red, "Moving the chrome into view draws it again.");
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void OffscreenCustomBorderKeepsItsPainterStateForOverflowingChildren()
    {
        using var scene = Scene();
        using var border = new TransformingBorder { ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 40, 40) };
        using var child = new PaintProbe(Colors.Green);
        scene.Children.Add(border); border.Child = child;
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            border.Arrange(new Rect(0, 300, 40, 40)); child.Arrange(new Rect(0, -280, 20, 20));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(1, border.Draws, "Known ink alone does not authorize skipping custom context mutations.");
            CollectionAssert.Contains(surface.Context.FillColors, Colors.Green);
        }
        finally { renderer.Detach(); }
    }
    private sealed class TransformingBorder : DrawingBorder
    {
        internal int Draws;
        protected override void OnDraw(IDrawingContext context)
        { Draws++; context.ConcatTransform(DrawingTransform.Translation(1, 0)); }
    }

    [TestMethod]
    public void OffscreenShadowAvoidsRasterWorkButVisibleShadowInkIsNotCulled()
    {
        using var scene = Scene();
        using var border = new DrawingBorder { ClipToBounds = false,
            BoxShadow = new(new DrawingBoxShadow(0, 0, 10, 0, Colors.Red)) };
        scene.Children.Add(border);
        // This backend intentionally has no image capability: an attempted shadow
        // raster/draw fails, so an offscreen pass proves the expensive path is skipped.
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            border.Arrange(new Rect(0, 300, 40, 40));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, surface.Context.Depth);
            border.Arrange(new Rect(0, 205, 40, 40)); scene.InvalidateVisual();
            Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)),
                "The shadow extends into the viewport even though the border box does not.");
            Assert.AreEqual(0, surface.Context.Depth);
        }
        finally { renderer.Detach(); }
    }

    [TestMethod]
    public void NestedIdenticalViewportClipsAreElidedButNarrowMovedAndRotatedClipsRemain()
    {
        using var scene = Scene();
        var wrappers = Enumerable.Range(0, 20).Select(_ => new DrawingPanel()).ToArray();
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        try
        {
            IDrawingElement parent = scene;
            foreach (var wrapper in wrappers)
            {
                ((IDrawingContainer)parent).Children.Add(wrapper);
                wrapper.Arrange(new Rect(0, 0, 60, 40)); parent = wrapper;
            }
            renderer.Attach(surface); renderer.Resize(surface.Info);
            void Paint() { surface.Context.Clips = 0; renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)); Assert.AreEqual(0, surface.Context.Depth); }
            Paint(); Assert.AreEqual(2, surface.Context.Clips, "Root plus one viewport clip, not twenty identical template clips.");
            wrappers[^1].Arrange(new Rect(0, 0, 30, 40)); Paint(); Assert.AreEqual(3, surface.Context.Clips);
            wrappers[^1].Arrange(new Rect(1, 0, 60, 40)); Paint(); Assert.AreEqual(3, surface.Context.Clips);
            wrappers[^1].Arrange(new Rect(0, 0, 60, 40));
            wrappers[^1].RenderTransform = DrawingTransform.Rotation(.1); Paint(); Assert.AreEqual(3, surface.Context.Clips);
            wrappers[^1].RenderTransform = DrawingTransform.Identity;
            using var custom = new TransformingPanel(); using var child = new DrawingPanel();
            wrappers[^1].Children.Add(custom); custom.Children.Add(child);
            custom.Arrange(new Rect(0, 0, 60, 40)); child.Arrange(new Rect(0, 0, 60, 40));
            Paint(); Assert.AreEqual(3, surface.Context.Clips, "A custom OnDraw transform must not cause child clips to be elided.");
        }
        finally { renderer.Detach(); foreach (var wrapper in wrappers.Reverse()) wrapper.Dispose(); }
    }
    private sealed class TransformingPanel : DrawingPanel
    {
        protected override void OnDraw(IDrawingContext context) => context.ConcatTransform(DrawingTransform.Translation(1, 0));
    }
    [TestMethod]
    public void PaintingSkipsIdentityLayoutTranslationsButKeepsMovedAndTransformedNodes()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        using var child = new PaintProbe(Colors.Red);
        scene.Children.Add(panel); panel.Children.Add(child);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            panel.Arrange(new Rect(0, 0, 40, 40)); child.Arrange(new Rect(0, 0, 20, 20));
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(0, surface.Context.Transforms, "Zero-offset template wrappers need no backend matrix/command.");
            panel.Arrange(new Rect(10, 5, 40, 40));
            child.RenderTransform = DrawingTransform.Translation(2, 3);
            surface.Context.Transforms = 0; surface.Context.FillColors.Clear();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
            Assert.AreEqual(2, surface.Context.Transforms, "Parent layout and nonidentity render transforms must both remain.");
            CollectionAssert.AreEqual(new[] { Colors.Red }, surface.Context.FillColors);
        }
        finally { renderer.Detach(); }
    }
    private static DrawingScene Scene()
    { var scene = new DrawingScene(); scene.Arrange(new Rect(0, 0, 400, 200)); scene.OnLoaded(); return scene; }
    private static DrawingButton Button(IDrawingContainer parent, Rect rect)
    { var button = new DrawingButton(); button.Arrange(rect); parent.Children.Add(button); return button; }
    private static PointerEventArgs Pointer(double? x, double? y, int id = 0) =>
        new(PointerPhase.Pressed, PointerDeviceType.Mouse) { X = x, Y = y, Button = MouseButton.Left, PointerId = id };
    private static PointerEventArgs Touch(double x, double y, int id) =>
        new(PointerPhase.Pressed, PointerDeviceType.Touch) { X = x, Y = y, PointerId = id };

    [TestMethod]
    public void TreeRejectsCyclesDuplicateParentsAndLayerNesting()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        scene.Children.Add(panel);
        Assert.ThrowsExactly<InvalidOperationException>(() => panel.Children.Add(scene));
        Assert.ThrowsExactly<InvalidOperationException>(() => panel.Children.Add(panel));
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.Children.Add(panel));
        scene.Children.Remove(panel); Assert.IsNull(panel.VisualParent);
        scene.Children.Add(panel); Assert.AreSame(scene, panel.VisualParent);
    }
    [TestMethod]
    public void HitTestUsesNestedOffsetsClipVisibilityAndReversePaintOrder()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        panel.Arrange(new Rect(30, 20, 80, 60)); scene.Children.Add(panel);
        using var first = Button(panel, new Rect(10, 5, 120, 40));
        using var top = Button(panel, new Rect(10, 5, 40, 40));
        Assert.AreSame(top, scene.HitTest(new Point(45, 30)));
        top.IsHitTestVisible = false; Assert.AreSame(first, scene.HitTest(new Point(45, 30)));
        Assert.IsNull(scene.HitTest(new Point(115, 30))); // inside child, outside parent clip
        panel.IsVisible = false; Assert.IsNull(scene.HitTest(new Point(45, 30)));
    }
    [TestMethod]
    public void ZIndexUsesStableSiblingPaintOrderAndReverseHitOrder()
    {
        using var scene = Scene();
        using var red = new PaintProbe(Colors.Red);
        using var blue = new PaintProbe(Colors.Blue);
        using var green = new PaintProbe(Colors.Green);
        foreach (var child in new[] { red, blue, green })
        { child.Arrange(new Rect(0, 0, 40, 40)); scene.Children.Add(child); }
        Assert.AreSame(green, scene.HitTest(new Point(10, 10)));
        red.ZIndex = 2;
        Assert.AreSame(red, scene.HitTest(new Point(10, 10)));

        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        CollectionAssert.AreEqual(new[] { Colors.Blue, Colors.Green, Colors.Red }, surface.Context.FillColors);

        blue.ZIndex = 2;
        Assert.AreSame(blue, scene.HitTest(new Point(10, 10)));
        surface.Context.FillColors.Clear();
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        CollectionAssert.AreEqual(new[] { Colors.Green, Colors.Red, Colors.Blue }, surface.Context.FillColors);
        renderer.Detach();
    }
    [TestMethod]
    public void VisualStateProviderWithdrawalRestoresOrderAndRejectsInvalidTransforms()
    {
        using var scene = Scene();
        using var first = Button(scene, new Rect(0, 0, 40, 40));
        using var second = Button(scene, new Rect(0, 0, 40, 40));
        first.ZIndex = 1;
        Assert.AreSame(first, scene.HitTest(new Point(10, 10)));
        var animation = new object();
        first.SetValueFromProvider(DrawingElement.ZIndexProperty, -1,
            MicroSugar.Mxui.Data.BindableValuePriority.Animation, animation);
        Assert.AreSame(second, scene.HitTest(new Point(10, 10)));
        first.ClearValueFromProvider(DrawingElement.ZIndexProperty, animation);
        Assert.AreSame(first, scene.HitTest(new Point(10, 10)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => first.RenderTransform = default);
        Assert.AreEqual(DrawingTransform.Identity, first.RenderTransform);
    }
    [TestMethod]
    public void OpacityKeepsInputIndependentAndRequiresGroupCapabilityOnlyWhenNeeded()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        element.Opacity = 0;
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(0, surface.Context.Fills);
        Assert.AreSame(element, scene.HitTest(new Point(10, 10)));
        element.Opacity = 0.5;
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Context.Depth);
        element.Opacity = 1;
        renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, surface.Context.Fills);
        renderer.Detach();
    }
    [TestMethod]
    public void EffectChainIsImmutableAndClipMatchesHitTesting()
    {
        var items = new DrawingEffect[] { new DrawingClipEffect(new Rect(0, 0, 12, 12)) };
        var chain = new DrawingEffectChain(items);
        items[0] = new DrawingOpacityEffect(0.5);
        Assert.IsInstanceOfType<DrawingClipEffect>(chain[0]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingOpacityEffect(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingClipEffect(new Rect(0, 0, -1, 1)));
        Assert.ThrowsExactly<ArgumentNullException>(() => new DrawingEffectChain(null!));

        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(0, 0, 20, 20));
        element.Effects = chain;
        scene.Children.Add(element);
        Assert.AreSame(element, scene.HitTest(new Point(5, 5)));
        Assert.IsNull(scene.HitTest(new Point(15, 5)));
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(3, surface.Context.Clips); // Host, element bounds, then effect clip.
        var provider = new object();
        element.SetValueFromProvider(DrawingElement.EffectsProperty,
            new DrawingEffectChain(new DrawingClipEffect(new Rect(0, 0, 4, 4))),
            MicroSugar.Mxui.Data.BindableValuePriority.Animation, provider);
        Assert.IsNull(scene.HitTest(new Point(5, 5)));
        element.ClearValueFromProvider(DrawingElement.EffectsProperty, provider);
        Assert.AreSame(element, scene.HitTest(new Point(5, 5)));
        renderer.Detach();
    }

    [TestMethod]
    public void CustomEffectUsesExplicitHandlerAndImmutableInterfaceChain()
    {
        using var scene = Scene();
        var handler = new CustomEffectHandler(isRaster: true);
        scene.EffectHandlers.Register<CustomEffect>(handler);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            scene.EffectHandlers.Register<CustomEffect>(new CustomEffectHandler()));
        var effect = new CustomEffect(5);
        var source = new MutableEffectChain(effect);
        using var element = new PaintProbe(Colors.Red)
        {
            ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 20, 20), Effects = source
        };
        element.Arrange(new Rect(10, 10, 20, 20));
        scene.Children.Add(element);
        source.Replace(new CustomEffect(50));
        Assert.AreSame(effect, element.Effects[0]);
        var provider = new object();
        var provided = new MutableEffectChain(effect);
        element.SetValueFromProvider(DrawingElement.EffectsProperty, provided,
            MicroSugar.Mxui.Data.BindableValuePriority.Animation, provider);
        provided.Replace(new CustomEffect(50));
        Assert.AreSame(effect, element.Effects[0]);
        element.ClearValueFromProvider(DrawingElement.EffectsProperty, provider);
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out var bounds));
        Assert.AreEqual(new Rect(-5, -5, 30, 30), bounds);

        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, surface.Context.Fills);
        Assert.AreEqual(0, surface.Context.Depth);
        Assert.AreEqual(new Rect(-5, -5, 30, 30), handler.ReceivedBounds);
        renderer.Detach();
        Assert.IsInstanceOfType<IDrawingEffect>(new DrawingBlurEffect(1));
    }

    [TestMethod]
    public void UnregisteredOrUnboundedCustomEffectFallsBackSafely()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red)
        {
            ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 20, 20),
            Effects = DrawingEffectChain.From(new IDrawingEffect[] { new CustomEffect(5) })
        };
        element.Arrange(new Rect(10, 10, 20, 20));
        scene.Children.Add(element);
        Assert.IsFalse(DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out _));
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Context.Depth);

        scene.EffectHandlers.Register<CustomEffect>(new CustomEffectHandler(knownBounds: false));
        Assert.IsFalse(DrawingEffectBounds.TryCalculate(element, scene.EffectHandlers, out _));
        var tracker = new DrawingDamageTracker();
        tracker.Capture(scene, tracker.Version);
        tracker.Record(scene, element);
        Assert.IsNull(tracker.Pending);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, surface.Context.Fills);
        Assert.AreEqual(0, surface.Context.Depth);
        renderer.Detach();
    }

    [TestMethod]
    public void OpacityEffectUsesGroupCapabilityAndZeroSkipsDrawing()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        element.Effects = new DrawingEffectChain(new DrawingOpacityEffect(0));
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(0, surface.Context.Fills);
        Assert.AreSame(element, scene.HitTest(new Point(5, 5)));
        element.Effects = new DrawingEffectChain(new DrawingOpacityEffect(0.5));
        Assert.ThrowsExactly<NotSupportedException>(() => renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Context.Depth);
        renderer.Detach();
    }
    [TestMethod]
    public void RasterEffectsValidateAndRequireBackendCapability()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingBlurEffect(double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DrawingBlurEffect(65));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            new DrawingDropShadowEffect(1, double.PositiveInfinity, 0, Colors.Black));
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(0, 0, 20, 20));
        element.Effects = new DrawingEffectChain(new DrawingBlurEffect(1));
        scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        Assert.ThrowsExactly<NotSupportedException>(() =>
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Context.Depth);
        renderer.Detach();
    }
    [TestMethod]
    public void SceneRendererTicksAnimationFromFrameDelta()
    {
        using var scene = Scene();
        using var element = new DrawingPanel();
        scene.Children.Add(element);
        using var animation = scene.Animations.Start(element, DrawingElement.WidthProperty,
            new DrawingDoubleTimeline(10, 20, TimeSpan.FromMilliseconds(100)));
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.FromMilliseconds(25), TimeSpan.FromMilliseconds(25)));
        Assert.AreEqual(12.5d, element.Width, 1e-12);
        renderer.Render(new(2, TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(75)));
        Assert.AreEqual(20d, element.Width, 1e-12);
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
        renderer.Detach();
    }
    [TestMethod]
    public void DamageTracksOldAndNewTransformedBoundsAndFallsBackForLayout()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        element.RenderTransform = DrawingTransform.Translation(10, 0);
        Assert.AreEqual(new Rect(0, 0, 30, 20), scene.PendingDamage);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        element.ZIndex = 1;
        Assert.AreEqual(new Rect(10, 0, 20, 20), scene.PendingDamage);
        renderer.Render(new(3, TimeSpan.Zero, TimeSpan.Zero));
        element.Width = 40; // Layout invalidation cascades to the root.
        Assert.IsNull(scene.PendingDamage);
        renderer.Detach();
    }
    [TestMethod]
    public void InvalidationDuringPaintForcesNextFrameToRepaintAll()
    {
        using var scene = Scene();
        using var element = new InvalidatingPaintProbe();
        element.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(element);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        element.InvalidateDuringNextDraw = true;
        element.InvalidateVisual();
        Assert.AreEqual(new Rect(0, 0, 20, 20), scene.PendingDamage);
        renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero));
        Assert.IsNull(scene.PendingDamage);
        renderer.Detach();
    }
    [TestMethod]
    public void LayerBudgetRejectsOversizedGroupBeforeBackendAllocation()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red) { Opacity = 0.5 };
        element.Arrange(new Rect(0, 0, 20, 20));
        scene.Children.Add(element);
        scene.LayerBudgetBytes = 1024;
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero)));
        Assert.AreEqual(0, surface.Context.Depth);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => scene.LayerBudgetBytes = 0);
        renderer.Detach();
    }
    [TestMethod]
    public void DeclaredInkBoundsAllowPartialDamageAroundShadow()
    {
        using var scene = new DrawingScene();
        scene.Arrange(new Rect(0, 0, 100, 100));
        using var button = new DrawingButton
        {
            ClipToBounds = false,
            LocalInkBounds = new Rect(0, 0, 20, 20),
            Effects = new DrawingEffectChain(new DrawingDropShadowEffect(1, 4, 6, Colors.Black))
        };
        button.Arrange(new Rect(10, 10, 20, 20));
        scene.Children.Add(button);
        var tracker = new DrawingDamageTracker();
        tracker.Capture(scene, tracker.Version);
        tracker.Record(scene, button);
        Assert.AreEqual(new Rect(9, 10, 30, 31), tracker.Pending);
    }
    [TestMethod]
    public void EffectBoundsRespectInnerToOuterChainOrder()
    {
        using var button = new DrawingButton
        {
            ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 20, 20)
        };
        button.Arrange(new Rect(0, 0, 20, 20));
        button.Effects = new DrawingEffectChain(new DrawingBlurEffect(1),
            new DrawingClipEffect(new Rect(0, 0, 20, 20)));
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(button, out var outerBlur));
        Assert.AreEqual(new Rect(-5, -5, 30, 30), outerBlur);
        button.Effects = new DrawingEffectChain(new DrawingClipEffect(new Rect(0, 0, 20, 20)),
            new DrawingBlurEffect(1));
        Assert.IsTrue(DrawingEffectBounds.TryCalculate(button, out var outerClip));
        Assert.AreEqual(new Rect(0, 0, 20, 20), outerClip);
    }
    [TestMethod]
    public void NestedRenderTransformsMatchHitClipAndPointerLocalCoordinates()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        panel.Arrange(new Rect(30, 20, 60, 50));
        panel.RenderTransform = DrawingTransform.Translation(40, 0);
        scene.Children.Add(panel);
        using var button = new PaintProbe(Colors.Red);
        button.Arrange(new Rect(10, 5, 20, 20));
        panel.Children.Add(button);
        button.RenderTransform = DrawingTransform.Scaling(2, 2);
        Assert.AreSame(button, scene.HitTest(new Point(90, 35)));
        Assert.IsNull(scene.HitTest(new Point(50, 35)));
        double? localX = null, localY = null;
        button.PointerPressed += (_, e) => { localX = e.X; localY = e.Y; };
        scene.OnPointerPressed(Pointer(90, 35));
        Assert.AreEqual(5d, localX);
        Assert.AreEqual(5d, localY);
        scene.OnPointerReleased(Pointer(90, 35));

        button.Arrange(new Rect(50, 5, 20, 20));
        Assert.IsNull(scene.HitTest(new Point(150, 35)));
        panel.ClipToBounds = false;
        Assert.AreSame(button, scene.HitTest(new Point(150, 35)));

        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info);
        renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(4, surface.Context.Transforms);
        renderer.Detach();
    }
    [TestMethod]
    public void RotationCanHitOutsideOriginalLayoutRectAndKeepsLocalPointerCoordinates()
    {
        using var scene = Scene();
        using var element = new PaintProbe(Colors.Red);
        element.Arrange(new Rect(50, 50, 20, 10));
        element.RenderTransform = DrawingTransform.Rotation(Math.PI / 2);
        scene.Children.Add(element);
        Assert.AreSame(element, scene.HitTest(new Point(45, 55)));
        Assert.IsNull(scene.HitTest(new Point(55, 55)));
        double? localX = null, localY = null;
        element.PointerPressed += (_, e) => { localX = e.X; localY = e.Y; };
        scene.OnPointerPressed(Pointer(45, 55));
        Assert.AreEqual(5d, localX!.Value, 1e-12);
        Assert.AreEqual(5d, localY!.Value, 1e-12);
        scene.OnPointerReleased(Pointer(45, 55));
    }
    [TestMethod]
    public void CaptureRoutesLocalCoordinatesAndDoesNotActivateSibling()
    {
        using var scene = Scene();
        using var a = Button(scene, new Rect(20, 10, 80, 40));
        using var b = Button(scene, new Rect(120, 10, 80, 40));
        var clicks = 0; a.Click += (_, _) => clicks++; b.Click += (_, _) => clicks += 100;
        double? local = null; a.PointerPressed += (_, e) => local = e.X;
        scene.OnPointerPressed(Pointer(25, 15)); Assert.AreEqual(5d, local);
        scene.OnPointerMoved(Pointer(130, 15)); Assert.IsFalse(a.IsPressed);
        scene.OnPointerReleased(Pointer(130, 15)); Assert.AreEqual(0, clicks);
        scene.OnPointerPressed(Pointer(25, 15)); scene.OnPointerMoved(Pointer(130, 15));
        scene.OnPointerMoved(Pointer(25, 15)); scene.OnPointerReleased(Pointer(25, 15));
        scene.OnPointerReleased(Pointer(25, 15)); Assert.AreEqual(1, clicks);
        Assert.IsNull(scene.CapturedElement);
    }
    [TestMethod]
    public void IndependentPointersCaptureMoveAndReleaseTheirOwnTargets()
    {
        using var scene = Scene();
        using var a = Button(scene, new Rect(0, 0, 80, 40));
        using var b = Button(scene, new Rect(100, 0, 80, 40));
        var aClicks = 0; var bClicks = 0;
        a.Click += (_, _) => aClicks++;
        b.Click += (_, _) => bClicks++;
        var aMoves = 0; var bMoves = 0;
        a.PointerMoved += (_, e) => { Assert.AreEqual(1, e.PointerId); aMoves++; };
        b.PointerMoved += (_, e) => { Assert.AreEqual(2, e.PointerId); bMoves++; };

        scene.OnPointerPressed(Pointer(10, 10, 1));
        scene.OnPointerPressed(Pointer(110, 10, 2));
        Assert.AreEqual(2, scene.CaptureCount);
        Assert.IsNull(scene.CapturedElement);
        Assert.AreSame(a, scene.GetCapturedElement(1));
        Assert.AreSame(b, scene.GetCapturedElement(2));
        scene.OnPointerMoved(Pointer(110, 10, 1));
        scene.OnPointerMoved(Pointer(10, 10, 2));
        Assert.AreEqual(1, aMoves); Assert.AreEqual(1, bMoves);
        scene.OnPointerReleased(Pointer(110, 10, 1));
        Assert.IsNull(scene.GetCapturedElement(1));
        Assert.AreSame(b, scene.GetCapturedElement(2));
        scene.OnPointerReleased(Pointer(110, 10, 2));
        Assert.AreEqual(0, aClicks); Assert.AreEqual(1, bClicks);
        Assert.AreEqual(0, scene.CaptureCount);
    }
    [TestMethod]
    public void TwoTouchesWithoutMouseButtonsCanActivateIndependentButtons()
    {
        using var scene = Scene();
        using var a = Button(scene, new Rect(0, 0, 80, 40));
        using var b = Button(scene, new Rect(100, 0, 80, 40));
        scene.OnGotFocus(EventArgs.Empty);
        var aClicks = 0; var bClicks = 0;
        a.Click += (_, _) => aClicks++;
        b.Click += (_, _) => bClicks++;
        scene.OnPointerPressed(Touch(10, 10, 1));
        scene.OnPointerPressed(Touch(110, 10, 2));
        Assert.AreEqual(2, scene.CaptureCount);
        Assert.IsTrue(a.IsPressed);
        Assert.IsTrue(b.IsPressed);
        scene.OnPointerReleased(Touch(10, 10, 1));
        scene.OnPointerReleased(Touch(110, 10, 2));
        Assert.AreEqual(1, aClicks); Assert.AreEqual(1, bClicks);
        Assert.AreEqual(0, scene.CaptureCount);
    }
    [TestMethod]
    public void CancelByPointerIdAndInvalidationLeaveOtherCapturesIntact()
    {
        using var scene = Scene();
        using var a = Button(scene, new Rect(0, 0, 80, 40));
        using var b = Button(scene, new Rect(100, 0, 80, 40));
        var cancellations = new List<int?>();
        a.PointerCancelled += (_, e) => cancellations.Add(e.PointerId);
        b.PointerCancelled += (_, e) => cancellations.Add(e.PointerId);
        scene.OnPointerPressed(Pointer(10, 10, 1));
        scene.OnPointerPressed(Pointer(110, 10, 2));
        scene.OnPointerCancelled(new(PointerPhase.Cancelled, PointerDeviceType.Touch) { PointerId = 1 });
        Assert.AreEqual(1, scene.CaptureCount);
        Assert.AreSame(b, scene.GetCapturedElement(2));
        b.IsEnabled = false;
        Assert.AreEqual(0, scene.CaptureCount);
        CollectionAssert.AreEqual(new int?[] { 1, 2 }, cancellations);

        b.IsEnabled = true;
        scene.OnPointerPressed(Pointer(10, 10, 1));
        scene.OnPointerPressed(Pointer(110, 10, 2));
        scene.OnPointerCancelled();
        Assert.AreEqual(0, scene.CaptureCount);
        CollectionAssert.AreEquivalent(new int?[] { 1, 2 }, cancellations.Skip(2).ToArray());
    }
    [TestMethod]
    public void ForeignPointerUnknownReleaseAndClippedReleaseNeverActivate()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        panel.Arrange(new Rect(0, 0, 50, 50)); scene.Children.Add(panel);
        using var button = Button(panel, new Rect(0, 0, 100, 40));
        var clicks = 0; button.Click += (_, _) => clicks++;
        scene.OnPointerPressed(Pointer(10, 10, 1)); scene.OnPointerReleased(Pointer(10, 10, 2));
        Assert.AreSame(button, scene.CapturedElement);
        scene.OnPointerReleased(Pointer(null, null, 1)); Assert.AreEqual(0, clicks);
        scene.OnPointerPressed(Pointer(10, 10)); scene.OnPointerReleased(Pointer(70, 10)); Assert.AreEqual(0, clicks);
    }
    [TestMethod]
    public void RemovingDisablingAndHidingCancelFocusAndCapture()
    {
        using var scene = Scene(); using var button = Button(scene, new Rect(0, 0, 80, 40));
        scene.OnGotFocus(EventArgs.Empty); Assert.IsTrue(button.IsFocused);
        scene.OnPointerPressed(Pointer(10, 10)); button.IsEnabled = false;
        Assert.IsNull(scene.CapturedElement); Assert.IsFalse(button.IsFocused);
        button.IsEnabled = true; scene.OnPointerPressed(Pointer(10, 10));
        scene.Children.Remove(button); Assert.IsNull(scene.CapturedElement); Assert.IsFalse(button.IsPressed);
        scene.Children.Add(button); scene.OnPointerPressed(Pointer(10, 10)); scene.IsVisible = false;
        Assert.IsNull(scene.CapturedElement); Assert.IsFalse(button.IsFocused);
    }
    [TestMethod]
    public void LogicalTabNavigatesSiblingsAndLetsBoundaryReturnToNative()
    {
        using var scene = Scene(); using var a = Button(scene, new Rect(0, 0, 80, 40));
        using var b = Button(scene, new Rect(100, 0, 80, 40));
        scene.OnGotFocus(EventArgs.Empty); Assert.AreSame(a, scene.FocusedElement);
        var tab = new KeyEventArgs(Key.Tab); scene.OnKeyDown(tab);
        Assert.IsTrue(tab.Handled); Assert.IsFalse(a.IsFocused); Assert.IsTrue(b.IsFocused);
        var boundary = new KeyEventArgs(Key.Tab); scene.OnKeyDown(boundary); Assert.IsFalse(boundary.Handled);
        var shift = new KeyEventArgs(Key.Tab, ModifierKeys.Shift); scene.OnKeyDown(shift); Assert.IsTrue(a.IsFocused);
        var clicks = 0; a.Click += (_, _) => clicks++;
        scene.OnKeyDown(new(Key.Space)); scene.OnLostFocus(EventArgs.Empty);
        scene.OnGotFocus(EventArgs.Empty); scene.OnKeyUp(new(Key.Space)); Assert.AreEqual(0, clicks);
    }
    [TestMethod]
    public void ReentrantRemovalFromClickClearsStateAndChildChangesInvalidateLayer()
    {
        using var scene = Scene(); using var button = Button(scene, new Rect(0, 0, 80, 40));
        var frames = 0; scene.Invalidated += (_, _) => frames++;
        using (scene.BeginUpdate()) button.Content = "new";
        Assert.AreEqual(1, frames);
        button.Click += (_, _) => scene.Children.Remove(button);
        scene.OnPointerPressed(Pointer(10, 10)); scene.OnPointerReleased(Pointer(10, 10));
        Assert.IsNull(scene.CapturedElement); Assert.IsNull(scene.FocusedElement); Assert.IsNull(button.VisualParent);
    }
    [TestMethod]
    public void PresentationLeaseIsExclusiveAndBorrowedChildrenSurviveLayerDisposal()
    {
        using var scene = Scene(); using var button = Button(scene, new Rect(0, 0, 80, 40));
        var first = scene.AcquirePresentation();
        Assert.ThrowsExactly<InvalidOperationException>(() => scene.AcquirePresentation());
        first.Dispose(); first.Dispose(); using var second = scene.AcquirePresentation();
        scene.Dispose(); Assert.IsFalse(button.IsDisposed); Assert.IsNull(button.VisualParent);
    }
    [TestMethod]
    public void OneDrawingSessionPaintsWholeTreeAndBalancesTransformsAndClips()
    {
        using var scene = Scene(); using var panel = new DrawingPanel();
        panel.Arrange(new Rect(10, 20, 100, 80)); scene.Children.Add(panel);
        using var a = new Probe(); a.Arrange(new Rect(2, 3, 20, 20)); panel.Children.Add(a);
        using var b = new Probe(); b.Arrange(new Rect(40, 3, 20, 20)); panel.Children.Add(b);
        var surface = new Surface(); var renderer = scene.CreateRenderer();
        renderer.Attach(surface); renderer.Resize(surface.Info); renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(1, surface.Begins); Assert.AreEqual(1, surface.Ends);
        Assert.AreEqual(2, surface.Context.Fills); Assert.AreEqual(0, surface.Context.Depth);
        Assert.AreEqual(4, surface.Context.Clips); Assert.AreEqual(3, surface.Context.Transforms);
        renderer.Detach(); Assert.AreEqual(1, a.Releases); Assert.AreEqual(1, b.Releases);
    }
    [TestMethod]
    public void NestedViewportCullingKeepsTransformedAndUnboundedOverflowButSkipsClippedSubtrees()
    {
        using var scene = Scene();
        using var viewport = new DrawingPanel(); viewport.Arrange(new Rect(20, 20, 40, 40)); scene.Children.Add(viewport);
        using var visible = new PaintProbe(Colors.Red); visible.Arrange(new Rect(0, 0, 20, 20)); viewport.Children.Add(visible);
        using var hidden = new PaintProbe(Colors.Blue); hidden.Arrange(new Rect(0, 80, 20, 20)); viewport.Children.Add(hidden);
        using var transformed = new PaintProbe(Colors.Green) { RenderTransform = DrawingTransform.Translation(0, -80) };
        transformed.Arrange(new Rect(20, 80, 20, 20)); viewport.Children.Add(transformed);
        using var escaping = new DrawingPanel { ClipToBounds = false };
        escaping.Arrange(new Rect(0, 80, 20, 20)); viewport.Children.Add(escaping);
        using var descendant = new PaintProbe(Colors.Black); descendant.Arrange(new Rect(0, -60, 20, 20)); escaping.Children.Add(descendant);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEquivalent(new[] { Colors.Red, Colors.Green, Colors.Black }, surface.Context.FillColors);
            Assert.AreEqual(0, surface.Context.Depth);
            escaping.ClipToBounds = true; surface.Context.FillColors.Clear();
            renderer.Render(new(2, TimeSpan.Zero, TimeSpan.Zero, new Rect(0, 0, 100, 150)));
            CollectionAssert.AreEquivalent(new[] { Colors.Red, Colors.Green }, surface.Context.FillColors);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void ViewportCullDoesNotRemoveRasterLayerSourcePixelsOutsideItsOutputInterest()
    {
        using var scene = Scene(); scene.EffectHandlers.Register<CustomEffect>(new SourceRasterHandler());
        using var viewport = new DrawingPanel(); viewport.Arrange(new Rect(0, 0, 40, 40)); scene.Children.Add(viewport);
        using var layer = new DrawingPanel { ClipToBounds = false, LocalInkBounds = new Rect(0, 0, 100, 100),
            Effects = new MutableEffectChain(new CustomEffect(20)) };
        layer.Arrange(new Rect(0, 0, 100, 100)); viewport.Children.Add(layer);
        using var source = new PaintProbe(Colors.Blue); source.Arrange(new Rect(0, 60, 20, 20)); layer.Children.Add(source);
        var surface = new Surface(); var renderer = scene.CreateRenderer(); renderer.Attach(surface); renderer.Resize(surface.Info);
        try
        {
            renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
            CollectionAssert.AreEqual(new[] { Colors.Blue }, surface.Context.FillColors,
                "The source may influence visible blur/shadow pixels; a raster handler must receive it conservatively.");
            Assert.AreEqual(0, surface.Context.Depth);
        }
        finally { renderer.Detach(); }
    }
    private sealed class SourceRasterHandler : DrawingEffectHandler<CustomEffect>
    {
        public override bool IsRaster => true;
        public override bool NeedsExpandedDamageBounds => true;
        public override int LayerCount => 1;
        protected override bool ContainsPoint(CustomEffect effect, Point point) => true;
        protected override bool TryExpandBounds(CustomEffect effect, Rect sourceBounds, out Rect bounds)
        { bounds = sourceBounds; return true; }
        protected override IDrawingState Push(CustomEffect effect, IDrawingContext context, long budgetBytes, Rect? sourceBounds)
            => context.Save();
    }
    private sealed class Probe : DrawingElement
    {
        public int Releases;
        protected override void OnDraw(IDrawingContext context) => context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Red);
        public override void ReleaseDrawingResources() => Releases++;
    }
    private sealed class PaintProbe(Color color) : DrawingElement
    {
        protected override void OnDraw(IDrawingContext context)
            => context.FillRectangle(new Rect(0, 0, 20, 20), color);
    }
    private sealed class InvalidatingPaintProbe : DrawingElement
    {
        public bool InvalidateDuringNextDraw;
        protected override void OnDraw(IDrawingContext context)
        {
            context.FillRectangle(new Rect(0, 0, 20, 20), Colors.Red);
            if (!InvalidateDuringNextDraw) return;
            InvalidateDuringNextDraw = false;
            InvalidateVisual();
        }
    }
    private sealed class CustomEffect(double padding) : IDrawingEffect
    {
        public double Padding { get; } = padding;
    }
    private sealed class MutableEffectChain(IDrawingEffect effect) : IDrawingEffectChain
    {
        private IDrawingEffect _effect = effect;
        public int Count => 1;
        public IDrawingEffect this[int index] => index == 0 ? _effect : throw new ArgumentOutOfRangeException(nameof(index));
        public void Replace(IDrawingEffect effect) => _effect = effect;
        public IEnumerator<IDrawingEffect> GetEnumerator()
        { yield return _effect; }
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }
    private sealed class CustomEffectHandler(bool knownBounds = true, bool isRaster = false)
        : DrawingEffectHandler<CustomEffect>
    {
        public Rect? ReceivedBounds { get; private set; }
        public override int LayerCount => isRaster ? 1 : 0;
        public override bool IsRaster => isRaster;
        protected override bool TryExpandBounds(CustomEffect effect, Rect sourceBounds, out Rect bounds)
        {
            bounds = new Rect(sourceBounds.X - effect.Padding, sourceBounds.Y - effect.Padding,
                sourceBounds.Width + 2 * effect.Padding, sourceBounds.Height + 2 * effect.Padding);
            return knownBounds;
        }
        protected override IDrawingState Push(CustomEffect effect, IDrawingContext context,
            long budgetBytes, Rect? sourceBounds)
        { ReceivedBounds = sourceBounds; return context.Save(); }
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public int Begins, Ends;
        public Context Context = new();
        public bool IsAvailable => true;
        public RenderSurfaceInfo Info { get; } = new(new Size(400, 200), 400, 200, 1, 0);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => this as T;
        public IDrawingSession BeginDraw() { Begins++; return new Session(this); }
        private sealed class Session(Surface owner) : IDrawingSession
        { public IDrawingContext Context => owner.Context; public void Dispose() => owner.Ends++; }
    }
    private sealed class Context : IDrawingContext
    {
        public int Fills, Depth, Clips, Transforms;
        public List<Color> FillColors { get; } = new();
        public IDrawingState Save() { Depth++; return new State(this); }
        public void ConcatTransform(DrawingTransform transform) => Transforms++;
        public void ClipRectangle(Rect bounds) => Clips++;
        public void FillRectangle(Rect bounds, Color color) { Fills++; FillColors.Add(color); }
        public void FillEllipse(Rect bounds, Color color) { }
        public void FillPath(IDrawingPath path, Color color, DrawingFillRule fillRule = DrawingFillRule.NonZero) { }
        public void StrokePath(IDrawingPath path, Color color, double width = 1) { }
        public void DrawLine(Point start, Point end, Color color, double width = 1) { }
        private sealed class State(Context owner) : IDrawingState { public void Dispose() => owner.Depth--; }
    }
}
