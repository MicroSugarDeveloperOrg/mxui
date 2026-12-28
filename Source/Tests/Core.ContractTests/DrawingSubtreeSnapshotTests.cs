using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed partial class DrawingSubtreeSnapshotTests
{
    [TestMethod]
    public void AtomicReplacementShowsExactlyOneCopyAtEveryCommit()
    {
        using var tree = new Fixture();
        tree.Surface.Recorder = new DrawingShapePerformanceTests.ProbeContext();
        tree.Child.Opacity = 1;
        tree.Child.Background = new SolidColorBrush(Color.FromArgb(128, 255, 0, 0));
        tree.Surface.AdditionalFeature = AtomicScenePresentation.Instance;
        tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true;
        int painted = 0;
        tree.Child.OnPaint = () => painted++;
        void Commit()
        {
            painted = 0;
            tree.Render();
            Assert.AreEqual(1, painted + tree.Feature.NativeLayers.ActiveLayerCount);
        }
        Commit();
        using var animation = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        var layer = tree.Feature.Layers.Single();
        Assert.AreEqual(0d, layer.Opacity);
        Commit();
        Assert.AreEqual(DrawingDecorationState.Native, animation.State);
        Assert.IsTrue(layer.Opacity > 0);
        animation.Dispose();
        Commit();
        Assert.AreEqual(1, painted);
    }

    [TestMethod]
    public void NonAtomicReplacementStillWaitsForVisibility()
    {
        using var tree = new Fixture();
        tree.Surface.Recorder = new DrawingShapePerformanceTests.ProbeContext();
        tree.Child.Opacity = 1;
        tree.Child.Background = new SolidColorBrush(Color.FromArgb(128, 255, 0, 0));
        tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true;
        tree.Feature.Shown = false;
        using var animation = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(1d, tree.Feature.Layers.Single().Opacity);
        tree.Render();
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Feature.Shown = true;
        tree.Render();
        Assert.IsTrue(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, animation.State);
    }

    internal sealed partial class Surface : IDeferredCompositionSurface
    {
        public bool IsCompositionPending => Feature is null;
        public event EventHandler? StateChanged;
        internal void Ready(Feature feature)
        {
            Feature = feature;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [TestMethod]
    public void SceneNativeHierarchyFailureReleasesEveryHiddenLayerBeforeSharedFallback()
    {
        using var tree = new Fixture(); tree.Feature.TreeEnabled = true; tree.Feature.FailTree = true; tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.IsNotNull(session.LastError);
        Assert.IsTrue(tree.Feature.Layers.Count > 1); Assert.IsTrue(tree.Feature.Layers.All(layer => layer.IsDisposed && layer.GroupStarts == 0));
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Render(); Assert.AreEqual(1, tree.Target.Opacity);
    }
    [TestMethod]
    public void SceneBuildsNativeHierarchyWithIsolatedParentOpacityAndWithdrawsOnContentChange()
    {
        using var tree = new Fixture(); tree.Feature.TreeEnabled = true;
        tree.Target.SetValueFromProvider(DrawingElement.OpacityProperty, .7, BindableValuePriority.Style, new object()); tree.Target.ClipToBounds = true;
        using var sibling = new DrawingBorder { Background = Brushes.Blue, Opacity = .4 };
        tree.Target.Children.Add(sibling); sibling.Arrange(new Rect(15, 8, 30, 25));
        tree.Render(); var expected = tree.Surface.Image!.CopyRgba32Pixels();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
        Assert.AreEqual(3, tree.Feature.TreeParts.Length); Assert.AreEqual(0d, tree.Feature.Layers[0].Opacity);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        var actual = TestSnapshots.Capture(160, 120, ctx =>
        {
            ((IImageDrawingContext)ctx).DrawImage(tree.Surface.Image!, new Rect(0, 0, 160, 120), new Rect(0, 0, 160, 120));
            void Draw(Layer node)
            {
                var entry = tree.Feature.TreeParts.Single(part => ReferenceEquals(part.Layer, node));
                using var save = ctx.Save();
                ctx.ConcatTransform(DrawingTransform.Translation(node.Bounds.X + node.X, node.Bounds.Y + node.Y));
                if (entry.Clip is { } clip) ctx.ClipRectangle(clip);
                using var opacity = ((IOpacityLayerDrawingContext)ctx).PushOpacity(entry.Parent is null ? .7 : node.Opacity);
                ((IImageDrawingContext)ctx).DrawImage(node.Image!, new Rect(0, 0, node.Image!.PixelWidth, node.Image.PixelHeight), new Rect(0, 0, node.Bounds.Width, node.Bounds.Height));
                foreach (var child in tree.Feature.TreeParts.Where(part => ReferenceEquals(part.Parent, node))) Draw(child.Layer);
            }
            Draw(tree.Feature.Layers[0]);
        }).CopyRgba32Pixels();
        Assert.AreEqual(0, actual.Zip(expected, (a, b) => Math.Abs(a - b)).Count(diff => diff > 3));
        tree.Child.Background = Brushes.Green;
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void LiveContentCoalescesRepaintWithoutRestartingPlaybackAndRetainsPixelsOnFailure()
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = true; tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render(); session.Pause();
        var layer = (MutableLayer)tree.Feature.Layers.Single(); var starts = layer.Starts;
        tree.Child.Background = Brushes.Blue; tree.Child.Background = Brushes.Green; tree.Child.InvalidateVisual();
        Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.AreEqual(0, layer.Updates);
        tree.Render(); Assert.AreEqual(1, layer.Updates); Assert.AreEqual(starts, layer.Starts); Assert.IsTrue(session.IsPaused);
        var previous = layer.Image; var failure = new FormatException("capture failure");
        tree.Child.OnPaint = () => throw failure; tree.Child.InvalidateVisual(); tree.Render();
        Assert.AreEqual(1, layer.Updates); Assert.AreSame(previous, layer.Image); Assert.AreSame(failure, session.LastError);
        Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.IsTrue(session.IsPaused);
        tree.Child.OnPaint = null; tree.Child.Background = Brushes.Blue; tree.Render();
        Assert.AreEqual(2, layer.Updates); Assert.AreEqual(starts, layer.Starts);
        var replacement = layer.Image!; var background = tree.Surface.Image!;
        var actual = TestSnapshots.Capture(background.PixelWidth, background.PixelHeight, ctx =>
        {
            ((IImageDrawingContext)ctx).DrawImage(background, new Rect(0, 0, background.PixelWidth, background.PixelHeight), new Rect(0, 0, 160, 120));
            ((IImageDrawingContext)ctx).DrawImage(replacement, new Rect(0, 0, replacement.PixelWidth, replacement.PixelHeight), layer.Bounds);
        }).CopyRgba32Pixels();
        session.Dispose(); tree.Render(); CollectionAssert.AreEqual(tree.Surface.Image!.CopyRgba32Pixels(), actual); tree.Render();
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }

    [TestMethod]
    public void LiveOpacityKeepsInputGeometryButRevokesWhenCaptureBoundsChange()
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = true; tree.Render();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        tree.Target.IsHitTestVisible = true;
        Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.IsFalse(tree.Feature.Layers[0].IsDisposed);
        session.Dispose(); tree.Target.IsHitTestVisible = false;
        using var next = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        tree.Target.Arrange(new Rect(20, 20, 80, 60));
        Assert.AreEqual(DrawingDecorationState.Shared, next.State);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void LiveOpacityKeepsRealButtonHitCaptureFocusAndClickAndWithdrawsForOverlappingContent(bool transform)
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = true;
        tree.Feature.PresentedInput = transform; tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
        tree.Scene.Children.Remove(tree.Target);
        using var grid = new DrawingGrid { Width = 100, Height = 80, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Black, ClipToBounds = true, LocalInkBounds = new Rect(0, 0, 100, 80) };
        using var button = new DrawingButton { Width = 28, Height = 18, ClipToBounds = true };
        tree.Scene.Content = grid; grid.Children.Add(button); var clicks = 0; button.Click += (_, _) => clicks++;
        tree.Render();
        var declarations = transform ? new[] { DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
            new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(45, 10)) }, TimeSpan.FromSeconds(1))) } : Declarations();
        using var session = tree.Scene.Decorations.StartSubtree(grid, declarations); tree.Render(); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        if (transform)
        {
            var layer = (MutableLayer)tree.Feature.Layers.Single();
            layer.Presentation = new(2, 1, DrawingTransform.Translation(layer.Bounds.X + 45, layer.Bounds.Y + 10));
            Assert.IsTrue(grid.RenderTransform.IsIdentity, "Displayed geometry must not replace a binding/model transform.");
            Assert.AreEqual(45, ((IDrawingResolvedTransform)grid).EffectiveRenderTransform.OffsetX);
        }
        var bounds = DrawingVisualGeometry.GetBounds(tree.Scene, button)!.Value;
        var x = bounds.X + bounds.Width / 2; var y = bounds.Y + bounds.Height / 2;
        Assert.AreSame(button, tree.Scene.HitTest(new Point(x, y)));
        var press = new PointerEventArgs(PointerPhase.Pressed, PointerDeviceType.Touch) { PointerId = 7, X = x, Y = y };
        tree.Scene.OnLoaded(); tree.Scene.OnGotFocus(EventArgs.Empty);
        Assert.AreSame(tree.Scene, DrawingTree.GetVisualRoot(button));
        var presentedLayer = (MutableLayer)tree.Feature.Layers.Single(); presentedLayer.PresentationReads = 0;
        tree.Scene.OnPointerPressed(press);
        Assert.AreSame(button, tree.Scene.GetCapturedElement(7)); Assert.AreSame(button, tree.Scene.FocusedElement);
        if (transform) Assert.AreEqual(1, presentedLayer.PresentationReads, "One routed input must use one displayed coordinate sample.");
        tree.Scene.OnPointerReleased(new PointerEventArgs(PointerPhase.Released, PointerDeviceType.Touch) { PointerId = 7, X = x, Y = y });
        Assert.AreEqual(1, clicks); Assert.IsNull(tree.Scene.GetCapturedElement(7));
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, session.State);
        if (transform)
        {
            presentedLayer.FailPresentationRead = true;
            _ = DrawingVisualGeometry.GetBounds(tree.Scene, button);
            Assert.AreEqual(DrawingDecorationState.Shared, session.State);
            Assert.IsNotNull(session.LastError); Assert.IsNull(grid.IndependentDisplayTransform);
            tree.AssertHandsOver();
        }
        using var later = new DrawingBorder { Background = Brushes.Blue, Width = 5, Height = 5 };
        // Membership changes remain an immediate safety boundary, including Popup overlays.
        tree.Scene.Children.Add(later); Assert.AreEqual(DrawingDecorationState.Shared, session.State);
    }
    [TestMethod]
    [DataRow(1d, false, false)] [DataRow(1.5d, false, false)] [DataRow(1d, true, false)] [DataRow(1.5d, true, false)]
    [DataRow(1d, true, true)] [DataRow(1.5d, true, true)]
    public void CompleteTreePixelsMatchSharedWithDescendantTransformsOpacityAndEffects(double scale, bool effects, bool clip)
    {
        using var tree = new Fixture(scale, effects);
        if (clip) tree.Target.Clip = DrawingGeometry.Ellipse(new Rect(0, 0, 60, 40));
        tree.Render(); var expected = tree.Surface.Image!;
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
        var layer = tree.Feature.Layers.Single(); Assert.AreEqual(0d, layer.Opacity); Assert.AreEqual(0, layer.Starts);
        Assert.AreSame(tree.Scene, tree.Target.VisualParent); Assert.IsTrue(tree.Target.IsVisible); Assert.AreEqual(1d, tree.Target.Opacity);
        tree.Now = TimeSpan.FromSeconds(10); Assert.AreEqual(TimeSpan.Zero, session.Position);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.AreEqual(1, layer.Starts);
        Assert.AreEqual(TimeSpan.Zero, session.Position); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        var actual = TestSnapshots.Capture(expected.PixelWidth, expected.PixelHeight, ctx =>
        {
            ((IImageDrawingContext)ctx).DrawImage(tree.Surface.Image!, new Rect(0, 0, expected.PixelWidth, expected.PixelHeight), new Rect(0, 0, 160, 120));
            ((IImageDrawingContext)ctx).DrawImage(layer.Image!, new Rect(0, 0, layer.Image!.PixelWidth, layer.Image.PixelHeight), layer.Bounds);
        }, scale).CopyRgba32Pixels(); var pixels = expected.CopyRgba32Pixels();
        var mismatches = actual.Zip(pixels, (a, b) => Math.Abs(a - b)).Count(diff => diff > 3);
        Assert.AreEqual(0, mismatches, "Snapshot and original subtree must agree, including complete effect output.");
        session.Dispose(); tree.Render(); CollectionAssert.AreEqual(pixels, tree.Surface.Image!.CopyRgba32Pixels()); tree.Render();
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void NewRetainedHandleRevokesFrozenPixelsBeforePresentationCanChange()
    {
        using var tree = new Fixture();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State);
        var visual = DrawingComposition.GetElementVisual(tree.Child);
        Assert.AreEqual(DrawingDecorationState.Shared, session.State);
        tree.AssertHandsOver();
        visual.OffsetX = 5;
        session.Dispose();
        using var required = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations(), DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(DrawingDecorationState.Rejected, required.State);
        Assert.AreEqual(1, tree.Feature.Creates, "A live shared handle must not be recaptured into unobserved frozen pixels.");
    }
    [TestMethod]
    public void InvalidationNotificationFailureStillReleasesNativeAndRestoresSharedPaintMembership()
    {
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        EventHandler hostile = (_, _) => throw new InvalidOperationException("application invalidation");
        tree.Scene.Invalidated += hostile;
        try
        {
            session.Invalidate(); Assert.IsNotNull(session.LastError);
            Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        }
        finally { tree.Scene.Invalidated -= hostile; }
        session.Dispose(); tree.Render();
    }
    [TestMethod]
    public void OrdinaryScenePaintCannotStartReplacementInTheMiddleOfAFrame()
    {
        using var tree = new Fixture(); tree.Child.OnPaint = () =>
            Assert.ThrowsExactly<InvalidOperationException>(() => tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()));
        tree.Render(); Assert.AreEqual(0, tree.Feature.Creates); Assert.AreEqual(0, tree.Scene.Decorations.ActiveCount);
    }
    [TestMethod]
    public void FractionalInkIsAlignedOutwardUsingBothSurfaceScales()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(1.5, true, scaleY: 2);
        tree.Target.Arrange(new Rect(30.25, 30.25, 70, 50));
        var analysis = tree.Scene.Decorations.AnalyzeSubtree(tree.Target); Assert.IsTrue(analysis.IsEligible, analysis.Reason);
        var bounds = analysis.SurfaceBounds;
        Assert.AreEqual(Math.Round(bounds.X * 1.5), bounds.X * 1.5, 1e-9);
        Assert.AreEqual(Math.Round(bounds.Y * 2), bounds.Y * 2, 1e-9);
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State); var image = tree.Feature.Layers.Single().Image!;
        Assert.AreEqual((int)Math.Ceiling(bounds.Width * 1.5), image.PixelWidth);
        Assert.AreEqual((int)Math.Ceiling(bounds.Height * 2), image.PixelHeight); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State);
    }
    [TestMethod]
    public void ExplicitRestartAfterSharedFallbackRequalifiesAndRawReentrancyDoesNotInheritHiddenFlag()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); var old = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations(), DrawingDecorationMode.SharedOnly);
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.IsTrue(old.IsDisposed); Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State);
        session.Dispose(); IIndependentCompositionLayer? raw = null;
        tree.Child.OnPaint = () =>
        {
            tree.Child.OnPaint = null;
            raw = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        };
        using var rejected = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        using (raw)
        {
            Assert.AreEqual(DrawingDecorationState.Shared, rejected.State); Assert.IsFalse(raw!.IsDisposed);
            Assert.AreEqual(1d, tree.Feature.Layers.Last().Opacity); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        }
    }
    [TestMethod]
    public void SemanticTextRemainsSharedWithTheSelectedSkiaRenderer()
    {
        using var tree = new Fixture(skia: true);
        using var text = new DrawingTextBlock { Text = "Snapshot", Foreground = Brushes.Blue };
        tree.Surface.WithLiveContext(() =>
        {
            tree.Target.Children.Add(text); text.Arrange(new Rect(0, 28, 65, 20)); tree.Render();
            using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
            Assert.AreEqual(DrawingDecorationState.Shared, session.State);
            StringAssert.Contains(session.Reason, "semantic");
            tree.Render(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
            Assert.IsNotNull(tree.Scene.GetRenderFeature<IDrawingSnapshotFeature>());
            session.Dispose(); tree.Render();
        });

    }
    [TestMethod]
    public void RootModelOpacityIsNotBakedAndBindingWithdrawalKeepsExternalValue()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); tree.Target.SetValueFromProvider(DrawingElement.OpacityProperty, .25, BindableValuePriority.Style, new object());
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        var layer = tree.Feature.Layers.Single();
        var alpha = layer.Image!.CopyRgba32Pixels().Where((_, index) => index % 4 == 3).Max();
        Assert.IsTrue(alpha >= 127, "Only descendant opacity should be baked into the snapshot.");
        tree.Render(); Assert.AreEqual(.25, layer.Opacity); Assert.AreEqual(.25, tree.Target.Opacity);
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4); tree.Target.SetBinding(DrawingElement.OpacityProperty, binding);
        Assert.AreEqual(DrawingDecorationState.Suppressed, session.State); Assert.AreEqual(.4, tree.Target.Opacity); tree.AssertHandsOver();
        session.Dispose(); Assert.AreEqual(.4, tree.Target.Opacity);
    }
    [TestMethod]
    public void NativeActivationReentrancyCannotResurrectAWithdrawnSnapshot()
    {
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Feature.Layers.Single().OnStart = () => tree.Child.Background = Brushes.Blue;
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void MutationWithdrawsSuppressionAndPreservesAnimationPhase()
    {
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        tree.Now = TimeSpan.FromMilliseconds(400); tree.Child.Background = Brushes.Blue;
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(.68, tree.Target.Opacity, 1e-9);
        tree.AssertHandsOver();
        Assert.IsTrue(tree.Surface.Image!.CopyRgba32Pixels().Where((_, index) => index % 4 == 2).Any(channel => channel > 0));
    }
    [TestMethod]
    public void PauseBeforePresentationDoesNotConsumeWaitingTime()
    {
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        session.Pause(); tree.Now = TimeSpan.FromSeconds(30); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State); Assert.IsTrue(session.IsPaused); Assert.AreEqual(TimeSpan.Zero, session.Position);
        session.Resume(); tree.Now += TimeSpan.FromMilliseconds(250); session.Invalidate(); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    public void SharedSubmissionFailureRestoresOriginalTreeAndNoNativeClockStarts()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Surface.FailSubmit = true; Assert.ThrowsExactly<InvalidOperationException>(tree.Render);
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.IsNotNull(session.LastError);
        Assert.AreEqual(0, tree.Feature.Layers.Single().Starts); Assert.IsTrue(tree.Feature.Layers.Single().IsDisposed);
        tree.Surface.FailSubmit = false; tree.Render(); Assert.IsTrue(tree.Target.IsVisible);
    }
    [TestMethod]
    public void ActivationFailureRestoresSharedInsteadOfLeavingABlankTree()
    {
        using var tree = new Fixture(); using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Feature.Layers.Single().FailStart = true; tree.Render();
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.IsNotNull(session.LastError);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsTrue(tree.Scene.PendingDamage is null); tree.Render();
    }
    [TestMethod]
    public void CaptureMutationAndReentrantStartCannotSuppressTheOriginal()
    {
        using var tree = new Fixture(); tree.Child.OnPaint = () =>
        { Assert.ThrowsExactly<InvalidOperationException>(() => tree.Scene.Decorations.StartSubtree(tree.Target, Declarations())); tree.Child.Background = Brushes.Green; };
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Child.OnPaint = null; tree.Render();
    }
    [TestMethod]
    public void LegacyBackendWithoutHiddenPublicationNeverRunsSnapshotPainter()
    {
        using var tree = new Fixture(); tree.Feature.Legacy = true;
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        Assert.AreEqual(DrawingDecorationState.Shared, session.State); Assert.AreEqual(0, tree.Feature.Creates);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void LaterSiblingInteractiveSemanticUnboundedOrAnimatedContentRemainsShared()
    {
        using var tree = new Fixture(); using var later = new DrawingBorder(); tree.Scene.Children.Add(later);
        Assert.IsFalse(tree.Scene.Decorations.AnalyzeSubtree(tree.Target).IsEligible); tree.Scene.Children.Remove(later);
        tree.Target.IsHitTestVisible = true; Assert.IsFalse(tree.Scene.Decorations.AnalyzeSubtree(tree.Target).IsEligible); tree.Target.IsHitTestVisible = false;
        using var button = new DrawingButton(); tree.Target.Children.Add(button); Assert.IsFalse(tree.Scene.Decorations.AnalyzeSubtree(tree.Target).IsEligible); tree.Target.Children.Remove(button);
        tree.Child.ClipToBounds = false; tree.Child.LocalInkBounds = null; Assert.IsFalse(tree.Scene.Decorations.AnalyzeSubtree(tree.Target).IsEligible); tree.Child.ClipToBounds = true;
        tree.Child.ClearValue(DrawingElement.OpacityProperty);
        using var animation = tree.Scene.Animations.Start(tree.Child, DrawingElement.OpacityProperty, new(1, .2, TimeSpan.FromSeconds(1)));
        animation.Pause(); Assert.IsFalse(tree.Scene.Decorations.AnalyzeSubtree(tree.Target).IsEligible);
    }
    [TestMethod]
    public void ResizeDetachAndRawPublicationRestoreAndReleasePendingOrActiveSnapshots()
    {
        using var tree = new Fixture(); var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Renderer.Resize(tree.Surface.Info); Assert.AreEqual(DrawingDecorationState.Shared, session.State); session.Dispose();
        session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        using var raw = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => Assert.AreEqual(DrawingDecorationState.Shared, session.State));
        Assert.IsFalse(raw.IsDisposed); session.Dispose(); raw.Dispose();
        session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Renderer.Detach();
        Assert.IsTrue(session.IsDisposed); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void TheLayerTakesOverInTheFrameThatRemovesTheSharedPixels(bool group)
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
        if (group) tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(4, 0), BindableValuePriority.Style, new object());
        double? covering = null; var starts = -1; Layer? layer = null; using var later = new PaintBorder { IsHitTestVisible = false };
        // Painted before the target, in the very frame that leaves the target out.
        tree.Scene.Children.Insert(0, later); later.Arrange(new Rect(0, 0, 5, 5));
        var declarations = group ? new[] { DrawingTranslationOffloadTests.Move() } : Declarations();
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, declarations);
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
        layer = tree.Feature.Layers.Single(); Assert.AreEqual(0d, layer.Opacity);
        later.OnPaint = () => { covering = layer.Opacity; starts = layer.Starts + layer.GroupStarts; };
        tree.Render();
        Assert.AreEqual(1d, covering, "The still layer must already cover the element when the shared frame drops it.");
        Assert.AreEqual(0, starts, "Motion starts only after that frame was submitted.");
        Assert.AreEqual(group ? 4d : 0d, layer.X, "The layer first appears where the shared element was.");
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason); Assert.AreEqual(1, layer.Starts + layer.GroupStarts);
    }
    [TestMethod]
    public void SharedPixelsStayUntilTheBackendHasProcessedTheLayer()
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = tree.Feature.PresentedInput = true; tree.Feature.PublicationReady = false;
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Render(); Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(0d, tree.Feature.Layers.Single().Opacity);
        // A host may have fixed the area of this frame already, so the removal belongs to a frame of its own.
        var painted = 0; tree.Child.OnPaint = () => painted++; var requested = 0; tree.Scene.Invalidated += (_, _) => requested++;
        tree.Feature.PublicationReady = true; tree.Render();
        Assert.AreEqual(1, painted, "The frame that finds the layer ready still shows the shared element.");
        Assert.IsTrue(requested > 0 && tree.Scene.HasPendingDamage, "The removal must request a complete repaint.");
        Assert.AreEqual(1d, tree.Feature.Layers.Single().Opacity); tree.Render(); Assert.AreEqual(1, painted);
        Assert.IsTrue(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
        Assert.AreEqual(TimeSpan.Zero, session.Position);
        session.Dispose();
        // Never wait for good: a backend that reports nothing gets the previous behaviour.
        tree.Render(); tree.Feature.PublicationReady = false;
        using var silent = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, silent.State);
        for (var step = 0; step < 3; step++) { tree.Now += TimeSpan.FromSeconds(1); tree.Render(); }
        Assert.AreEqual(DrawingDecorationState.Native, silent.State, silent.Reason);
    }
    /// <summary>A backend that confirms visibility shows the still layer at its publication; the shared element goes only
    /// after that confirmation.</summary>
    [TestMethod]
    public void ABackendThatConfirmsVisibilityShowsTheLayerAtOnceAndKeepsSharedPixelsUntilThen()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true;
        tree.Feature.PublicationReady = tree.Feature.Shown = false;
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); var layer = tree.Feature.Layers.Single();
        Assert.AreEqual(1d, layer.Opacity, "The still layer is shown by its publication."); Assert.IsNotNull(layer.Image); Assert.AreEqual(0, layer.Starts + layer.GroupStarts);
        void StillShared()
        {
            tree.Render(); Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State);
            Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(0, layer.Starts + layer.GroupStarts);
        }
        StillShared(); tree.Feature.PublicationReady = true; StillShared(); // Processed is not on screen yet.
        tree.Feature.PublicationReady = false; tree.Feature.Shown = true; StillShared(); // Nor is an older answer.
        tree.Feature.PublicationReady = true; tree.Render();
        Assert.IsTrue(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason); Assert.AreEqual(1, layer.Starts + layer.GroupStarts);
    }
    [TestMethod]
    public void AMissingConfirmationWaitsNoLongerThanBefore()
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true; tree.Feature.Shown = false;
        using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations());
        tree.Now += TimeSpan.FromMilliseconds(490); tree.Render(); tree.Render();
        Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, session.State); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Now += TimeSpan.FromMilliseconds(20); tree.Render(); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, session.State, session.Reason);
    }
    [TestMethod]
    public void WithdrawalWhileWaitingForVisibilityLeavesNoLayerAndKeepsTheSharedElement()
    {
        using var tree = new Fixture(); tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true; tree.Feature.Shown = false;
        foreach (var dispose in new[] { false, true })
        {
            using var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
            Assert.AreEqual(1d, tree.Feature.Layers.Last().Opacity);
            if (dispose) session.Dispose(); else { session.Invalidate(); Assert.AreEqual(DrawingDecorationState.Shared, session.State); }
            tree.Render(); tree.Render();
            Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
            var painted = 0; tree.Child.OnPaint = () => painted++; tree.Scene.InvalidateVisual(); tree.Render(); Assert.AreEqual(1, painted);
        }
    }
    [TestMethod]
    public void TheLayerBecomesVisibleOnlyWithItsContentAndPlaceAndAFailedRevealFallsBack()
    {
        TestSnapshots.RequireBackend();
        foreach (var fail in new[] { false, true })
        {
            using var tree = new Fixture(); tree.Feature.MutableContent = tree.Feature.PresentedInput = tree.Feature.ConfirmsVisibility = true;
            tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation; var order = new List<string>();
            tree.Target.SetValueFromProvider(DrawingElement.RenderTransformProperty, DrawingTransform.Translation(4, 0), BindableValuePriority.Style, new object());
            tree.Feature.Created = layer => layer.OnValue = property =>
            {
                order.Add(property.Name); if (property != CompositionVisual.OpacityProperty || layer.Opacity == 0) return;
                Assert.IsNotNull(layer.Image); if (fail) throw new InvalidOperationException("commit");
            };
            using var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { DrawingTranslationOffloadTests.Move() });
            Assert.AreEqual("Opacity", order[^1]); Assert.IsTrue(order.Contains("OffsetX"), string.Join(",", order));
            Assert.AreEqual(fail ? DrawingDecorationState.Shared : DrawingDecorationState.AwaitingPresentation, session.State, session.Reason);
            if (fail) { tree.Render(); tree.Render(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsNotNull(session.LastError); }
        }
    }
    [TestMethod]
    public void StoppedOrRestartedPlaybackNeverLeavesTwoLayersOrOutlivesItsElement()
    {
        using var tree = new Fixture(); var session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        session.Dispose(); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); tree.AssertHandsOver();
        session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render(); session.Dispose();
        using (var next = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()))
        {
            Assert.AreEqual(DrawingDecorationState.AwaitingPresentation, next.State, next.Reason);
            Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount); tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, next.State, next.Reason);
            // A resize keeps the pixels until the resized frame is painted.
            tree.Host.SetFrame(default); Assert.AreEqual(DrawingDecorationState.Shared, next.State); tree.AssertHandsOver();
        }
        tree.Render(); session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render();
        tree.Scene.Children.Remove(tree.Target); Assert.IsTrue(session.IsDisposed);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount, "An element that left the scene must disappear at once.");
        tree.Scene.Children.Add(tree.Target); tree.Target.Arrange(new Rect(30, 30, 70, 50)); tree.Render();
        // Withdrawn first and removed in the same turn: the layer goes with the next shared frame, not one later.
        session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render(); session.Dispose();
        tree.Scene.Children.Remove(tree.Target); tree.Render(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Scene.Children.Add(tree.Target); tree.Target.Arrange(new Rect(30, 30, 70, 50)); tree.Render();
        session = tree.Scene.Decorations.StartSubtree(tree.Target, Declarations()); tree.Render(); session.Dispose();
        tree.Renderer.Detach(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
}
