using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingDecorationSchedulerTests
{
    private static DrawingStyleAnimation[] Declarations(DrawingAnimationFillMode fill = DrawingAnimationFillMode.Both)
        => new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 0) }, TimeSpan.FromSeconds(1))).WithFillMode(fill) };
    private static DrawingCompositionPublication Publication(DrawingCompositionPlacement placement = DrawingCompositionPlacement.SurfaceOverlay)
        => new(new Rect(0, 0, 20, 10), new Rect(0, 0, 20, 10), placement, DrawingCompositionSnapshotGuarantees.FixedDecoration);
    [TestMethod]
    public void FrameworkSuppliesNativeExclusivityAndOwnsLeaseWithoutApplicationBookkeeping()
    {
        using var tree = new Fixture(); using var playback = tree.Scheduler.Start(tree.Target, Declarations(), Publication(DrawingCompositionPlacement.TargetOverlay), _ => tree.Paints++);
        Assert.AreEqual(DrawingDecorationState.Native, playback.State); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.AreEqual(1, tree.Paints); Assert.AreEqual(1d, tree.Target.Opacity); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        playback.Dispose(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.AreEqual(0, tree.Scheduler.ActiveCount);
    }
    [TestMethod]
    public void NativeRevocationContinuesAtElapsedPositionAndDoesNotDoubleCountFirstFrame()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Now = TimeSpan.FromMilliseconds(400);
        playback.Invalidate(); Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
        Assert.AreEqual(.6, tree.Target.Opacity, 1e-9); Assert.AreEqual(TimeSpan.FromMilliseconds(400), playback.Position);
        tree.Now += TimeSpan.FromMilliseconds(100); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(.5, tree.Target.Opacity, 1e-9); Assert.AreEqual(TimeSpan.FromMilliseconds(500), playback.Position);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.4, tree.Target.Opacity, 1e-9);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.AreEqual(1, tree.Feature.Creates);
    }
    [TestMethod]
    public void PauseTimeIsExcludedFromHandoffAndResumeUsesSharedClock()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Now = TimeSpan.FromMilliseconds(250); playback.Pause();
        tree.Now = TimeSpan.FromSeconds(10); playback.Invalidate();
        Assert.IsTrue(playback.IsPaused); Assert.AreEqual(.75, tree.Target.Opacity, 1e-9);
        playback.Resume(); tree.Now += TimeSpan.FromMilliseconds(100); tree.Scene.Animations.Tick(TimeSpan.FromSeconds(10));
        Assert.AreEqual(.65, tree.Target.Opacity, 1e-9); Assert.IsFalse(playback.IsPaused);
    }
    [TestMethod]
    public void NativeCompletionAndNoneFillRestoreUnderlyingStyleOnLateHandoff()
    {
        using var tree = new Fixture(); tree.Target.SetValueFromProvider(DrawingElement.OpacityProperty, .3, BindableValuePriority.Style, new object());
        using var playback = tree.Scheduler.Start(tree.Target, Declarations(DrawingAnimationFillMode.None), Publication(), _ => { });
        tree.Now = TimeSpan.FromSeconds(2); Assert.IsTrue(playback.IsCompleted); playback.Invalidate();
        Assert.IsTrue(playback.IsCompleted); Assert.AreEqual(.3, tree.Target.Opacity); Assert.AreEqual(ValueSource.Style, tree.Target.GetValueSource(DrawingElement.OpacityProperty));
    }
    [TestMethod]
    public void ExistingExternalLayersOrAnotherManagedSessionKeepTheNewGroupShared()
    {
        using var tree = new Fixture(); using var external = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        using var blocked = tree.Start(); Assert.AreEqual(DrawingDecorationState.Shared, blocked.State); Assert.AreEqual(1, tree.Feature.Creates);
        Assert.IsFalse(external.IsDisposed); blocked.Dispose(); external.Dispose();
        using var first = tree.Start(); using var other = new DrawingBorder { IsHitTestVisible = false }; tree.Scene.Children.Insert(0, other);
        // Membership conservatively revokes the old native lease; republish after the stable tree change.
        first.Dispose(); using var native = tree.Start();
        using var second = tree.Scheduler.Start(other, Declarations(), Publication(), _ => Assert.Fail());
        Assert.AreEqual(DrawingDecorationState.Shared, second.State); Assert.AreEqual(DrawingDecorationState.Native, native.State);
        Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void DirectPublicationRevokesManagedNativeBeforeItsPainterAndKeepsExternalOwnership()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Now = TimeSpan.FromMilliseconds(300);
        using var external = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ =>
        { Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); });
        Assert.AreEqual(.7, tree.Target.Opacity, 1e-9); playback.Dispose(); Assert.IsFalse(external.IsDisposed);
        Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void PublicationReentrancyDoesNotInheritTheReservedPermit()
    {
        using var tree = new Fixture(); IIndependentCompositionLayer? external = null;
        using var playback = tree.Scheduler.Start(tree.Target, Declarations(), Publication(), _ =>
        { external = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { }); });
        using (external)
        {
            Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
            Assert.AreEqual(1, tree.Feature.Layers.Count(layer => !layer.IsDisposed)); Assert.IsFalse(external!.IsDisposed);
        }
    }
    [TestMethod]
    public void HostDpiGeometryOrHideRevokesTheRegisteredSlotWithoutExplicitLeaseSubscriptions()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Now = TimeSpan.FromMilliseconds(200);
        tree.Host.Change(); Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void BindingWinsImmediatelyInNativeAndSharedRoutesAndIsNeverClearedOnCancel()
    {
        using var tree = new Fixture(); using var playback = tree.Start();
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4); tree.Target.SetBinding(DrawingElement.OpacityProperty, binding);
        Assert.AreEqual(DrawingDecorationState.Suppressed, playback.State); Assert.AreEqual(.4, tree.Target.Opacity); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        playback.Dispose(); tree.Target.ClearValue(DrawingElement.OpacityProperty);
        using var shared = tree.Scheduler.Start(tree.Target, Declarations(), Publication(), _ => Assert.Fail(), mode: DrawingDecorationMode.SharedOnly);
        tree.Target.Opacity = .2; Assert.AreEqual(DrawingDecorationState.Suppressed, shared.State); Assert.AreEqual(.2, tree.Target.Opacity);
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations); shared.Dispose(); Assert.AreEqual(.2, tree.Target.Opacity);
    }
    [TestMethod]
    public void SameTargetReplacementAndTargetDetachReleaseAllOwnedResources()
    {
        using var tree = new Fixture(); var old = tree.Start(); using var current = tree.Start();
        Assert.IsTrue(old.IsDisposed); Assert.AreEqual(1, tree.Scheduler.ActiveCount); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Scene.Children.Remove(tree.Target); Assert.IsTrue(current.IsDisposed); Assert.AreEqual(0, tree.Scheduler.ActiveCount);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
    }
    [TestMethod]
    public void RendererDetachStopsSharedAndNativeAndRejectsReentrantStartup()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); var rejected = false;
        playback.StateChanged += (_, _) =>
        { if (playback.IsDisposed) { Assert.ThrowsExactly<InvalidOperationException>(() => tree.Start()); rejected = true; } };
        tree.Renderer.Detach(); Assert.IsTrue(playback.IsDisposed); Assert.IsTrue(rejected);
        Assert.AreEqual(0, tree.Scheduler.ActiveCount); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void DisposeDuringPainterAndSharedProviderCallbackCannotResurrectSessions()
    {
        using var tree = new Fixture(); using var playback = tree.Scheduler.Start(tree.Target, Declarations(), Publication(), _ => tree.Target.Dispose());
        Assert.IsTrue(playback.IsDisposed); Assert.AreEqual(0, tree.Scheduler.ActiveCount); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        using var second = new Fixture(); second.Target.BindablePropertySetCompleted += _ => second.Target.Dispose();
        using var shared = second.Scheduler.Start(second.Target, Declarations(), Publication(), _ => Assert.Fail(), mode: DrawingDecorationMode.SharedOnly);
        Assert.IsTrue(shared.IsDisposed); Assert.AreEqual(0, second.Scheduler.ActiveCount);
    }
    [TestMethod]
    public void CleanupFailureRemainsAccountedAndBlocksNewNativePixels()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Feature.Layers.Single().CleanupError = true;
        playback.Invalidate(); Assert.IsNotNull(playback.LastError); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => Assert.Fail()));
        Assert.AreEqual(1, tree.Feature.Creates);
        tree.Feature.Layers.Single().CleanupError = false; tree.Feature.Layers.Single().Dispose();
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void PauseFailureAndCallbackFailureAreRecordedAndTheWholeGroupFallsBack()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Feature.Layers.Single().PauseError = true;
        playback.StateChanged += (_, _) => throw new InvalidOperationException("diagnostic callback");
        playback.Pause(); Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.IsTrue(playback.IsPaused);
        Assert.IsNotNull(playback.LastError); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); playback.Resume();
    }
    [TestMethod]
    public void NativeUiThreadAlternativeUsesTheSameRegisteredHostBoundary()
    {
        using var tree = new Fixture(native: true); using var playback = tree.Start();
        Assert.AreEqual(IndependentCompositionRoute.NativeUiThread, playback.Route); Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void CompetingAnimationSuppressesTheOwnedGroupWithoutClearingItsProvider()
    {
        using var tree = new Fixture();
        using var owned = tree.Scheduler.Start(tree.Target, Declarations(), Publication(), _ => Assert.Fail(), mode: DrawingDecorationMode.SharedOnly);
        using var competitor = tree.Scene.Animations.Start(tree.Target, DrawingElement.OpacityProperty,
            new DrawingDoubleTimeline(.25, .5, TimeSpan.FromSeconds(1)));
        Assert.AreEqual(DrawingDecorationState.Suppressed, owned.State); Assert.AreEqual(.25, tree.Target.Opacity);
        owned.Dispose(); Assert.AreEqual(.25, tree.Target.Opacity); tree.Scene.Animations.Tick(TimeSpan.FromSeconds(1));
        Assert.AreEqual(.5, tree.Target.Opacity); competitor.Dispose(); Assert.AreEqual(1d, tree.Target.Opacity);
    }
    [TestMethod]
    public void DisposeInsideContributorAssignmentClearsOnlyTheOldProviderAfterCompletion()
    {
        using var tree = new Fixture();
        using var owned = tree.Scheduler.Start(tree.Target, Declarations(), Publication(), _ => Assert.Fail(), mode: DrawingDecorationMode.SharedOnly);
        tree.Target.BindableContributorsChanged += _ => owned.Dispose();
        tree.Target.Opacity = .35; Assert.IsTrue(owned.IsDisposed); Assert.AreEqual(.35, tree.Target.Opacity);
        Assert.AreEqual(ValueSource.Local, tree.Target.GetValueSource(DrawingElement.OpacityProperty));
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
    }
    [TestMethod]
    public void ReplacementRejectsReentrantStartupAndRechecksTargetLifetime()
    {
        using var tree = new Fixture(); using var old = tree.Start(); var rejected = false;
        old.StateChanged += (_, _) =>
        { if (old.IsDisposed) { Assert.ThrowsExactly<InvalidOperationException>(() => tree.Start()); rejected = true; } };
        using var current = tree.Start(); Assert.IsTrue(rejected); Assert.AreEqual(1, tree.Scheduler.ActiveCount);
        current.StateChanged += (_, _) => { if (current.IsDisposed) tree.Target.Dispose(); };
        Assert.ThrowsExactly<InvalidOperationException>(() => tree.Start()); Assert.AreEqual(0, tree.Scheduler.ActiveCount);
    }
    [TestMethod]
    public void FalseRegistryProviderIsRejectedAndItsUnregisteredLayerReleased()
    {
        using var tree = new Fixture(); tree.Feature.OmitRegistration = true;
        using var playback = tree.Start(); Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
        Assert.IsNotNull(playback.LastError); Assert.IsTrue(tree.Feature.Layers.Single().IsDisposed);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void RegistryProvidesOneLayerPerReservationAndDoesNotOwnExternalLayers()
    {
        using var tree = new Fixture(); var registry = tree.Feature.NativeLayers;
        Assert.AreSame(registry, NativeCompositionLayerRegistry.ForHost(tree.Host));
        Assert.IsTrue(registry.TryReserve(out var slot, out _)); using (slot)
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => slot!.Publish(() => null!));
            Assert.AreEqual(0, registry.ActiveLayerCount);
            using var layer = slot!.Publish(() => tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { }));
            Assert.ThrowsExactly<InvalidOperationException>(() => slot.Publish(() => tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => Assert.Fail())));
            Assert.AreEqual(1, tree.Feature.Creates);
        }
        using var external = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        tree.Host.Change(); Assert.IsFalse(external.IsDisposed); Assert.AreEqual(1, registry.ActiveLayerCount);
    }
    [TestMethod]
    public void ExternalLayerEndingNeverAutomaticallyRepromotesASharedGroup()
    {
        using var tree = new Fixture(); using var external = tree.Feature.CreateLayer(new Rect(0, 0, 4, 4), _ => { });
        using var playback = tree.Start(); external.Dispose(); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(1, tree.Feature.Creates);
        Assert.AreEqual(.9, tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    [DataRow(50)] [DataRow(350)] [DataRow(650)]
    public void HandoffKeepsOriginalDelayAlternateAndRepeatPhase(int milliseconds)
    {
        using var tree = new Fixture();
        var timeline = new DrawingDoubleKeyframeTimeline(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) },
            TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(100), repeatCount: 2, autoReverse: true);
        using var playback = tree.Scheduler.Start(tree.Target, new[] { DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, timeline) }, Publication(), _ => { });
        Assert.AreEqual(DrawingDecorationState.Native, playback.State); tree.Now = TimeSpan.FromMilliseconds(milliseconds);
        playback.Invalidate(); Assert.AreEqual(timeline.Evaluate(tree.Now), tree.Target.Opacity, 1e-9);
        tree.Now += TimeSpan.FromMilliseconds(20); tree.Scene.Animations.Tick(TimeSpan.FromSeconds(1));
        Assert.AreEqual(timeline.Evaluate(tree.Now), tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    public void InitiallyPausedDeclarationRemainsSharedAndDoesNotRunTheNativePainter()
    {
        using var tree = new Fixture();
        using var playback = tree.Scheduler.Start(tree.Target, new[] { Declarations()[0].WithPaused(true) }, Publication(), _ => Assert.Fail());
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.IsTrue(playback.IsPaused);
        tree.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); Assert.AreEqual(TimeSpan.Zero, playback.Position);
        playback.Resume(); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.9, tree.Target.Opacity, 1e-9);
        Assert.AreEqual(0, tree.Feature.Creates);
    }
    [TestMethod]
    public void SameGenerationResizeHandsOffButSurfaceReplacementStopsTheSession()
    {
        using var tree = new Fixture(); using var playback = tree.Start(); tree.Now = TimeSpan.FromMilliseconds(200);
        tree.Renderer.Resize(tree.Host.Surface.Info); Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
        ((Surface)tree.Host.Surface).Info = new(new Size(100, 100), 200, 200, 2, 2);
        tree.Renderer.Resize(tree.Host.Surface.Info); Assert.IsTrue(playback.IsDisposed);
        Assert.AreEqual(0, tree.Scheduler.ActiveCount); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
    [TestMethod]
    public void AncestorStyleIsRecheckedBeforePaintWithoutRestartingPausedPlayback()
    {
        using var tree = new Fixture();
        using var parent = tree.Wrap();
        using var playback = tree.Start();
        Assert.AreEqual(DrawingDecorationState.Native, playback.State);
        tree.Now = TimeSpan.FromMilliseconds(250);
        playback.Pause();
        parent.StyleClasses.Add("ancestor");
        parent.StyleClasses.Remove("ancestor");
        tree.Now = TimeSpan.FromSeconds(5);
        tree.Renderer.Render(new(1, tree.Now, TimeSpan.Zero));
        Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason);
        Assert.AreEqual(1, tree.Feature.Creates);
        Assert.AreEqual(TimeSpan.FromMilliseconds(250), playback.Position);
        playback.Resume();
        tree.Now += TimeSpan.FromMilliseconds(100);
        Assert.AreEqual(TimeSpan.FromMilliseconds(350), playback.Position);
    }

    [TestMethod, DataRow("opacity"), DataRow("transform"), DataRow("clip"), DataRow("cover")]
    public void AncestorStyleCannotHideAnIncompatibleChange(string change)
    {
        using var tree = new Fixture();
        using var parent = tree.Wrap();
        using var playback = tree.Start();
        Assert.AreEqual(DrawingDecorationState.Native, playback.State);
        parent.StyleClasses.Add("ancestor");
        switch (change)
        {
            case "opacity": parent.Opacity = .5; break;
            case "transform": parent.RenderTransform = DrawingTransform.Translation(3, 1); break;
            case "clip": parent.ClipToBounds = true; parent.Arrange(new Rect(0, 0, 8, 8)); break;
            case "cover": tree.Scene.Children.Add(new DrawingBorder { Width = 20, Height = 10 }); break;
        }
        tree.Renderer.Render(new(1, TimeSpan.Zero, TimeSpan.Zero));
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State);
    }

    private sealed class Fixture : IDisposable
    {
        public DrawingScene Scene { get; } = new(null); public DrawingBorder Target { get; } = new() { IsHitTestVisible = false };
        public Host Host { get; } public Feature Feature { get; } public DrawingDecorationScheduler Scheduler => Scene.Decorations;
        public IRenderSurfaceRenderer Renderer { get; } public TimeSpan Now; public int Paints;
        public Fixture(bool native = false)
        {
            Host = new(); Feature = new(Host, native); ((Surface)Host.Surface).Feature = Feature;
            Scene.Children.Add(Target); Renderer = Scene.CreateRenderer(); Renderer.Attach(Host.Surface); Renderer.Resize(Host.Surface.Info);
            Target.Arrange(new Rect(0, 0, 20, 10)); Scheduler.Now = () => Now;
        }
        public DrawingBorder Wrap()
        {
            Scene.Children.Remove(Target);
            Target.Width = 20; Target.Height = 10;
            var parent = new DrawingBorder { Child = Target, IsHitTestVisible = false };
            Scene.Children.Add(parent);
            Scene.Measure(100, 100);
            Scene.Arrange(new Rect(0, 0, 100, 100));
            Target.Arrange(new Rect(0, 0, 20, 10));
            return parent;
        }
        public DrawingDecorationAnimation Start() => Scheduler.Start(Target, Declarations(), Publication(), _ => Paints++);
        public void Dispose() { Renderer.Detach(); Scene.Dispose(); Target.Dispose(); Host.Dispose(); }
    }
    private sealed class Feature(Host host, bool native) : IRenderSurfaceIndependentCompositionFeature, IRenderSurfaceNativeCompositionFeature,
        IIndependentCompositionCapabilitiesProvider, INativeCompositionLayerRegistryProvider
    {
        public string Backend => "registered scheduler fake";
        public IndependentCompositionCapabilities IndependentCapabilities => native ? IndependentCompositionCapabilities.UiThread : IndependentCompositionCapabilities.PlatformClock;
        public NativeCompositionLayerRegistry NativeLayers => NativeCompositionLayerRegistry.ForHost(host);
        public int Creates; public bool OmitRegistration; public List<Layer> Layers { get; } = new();
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
            => OmitRegistration ? Create(painter) : NativeLayers.Publish(() => Create(painter));
        private IIndependentCompositionLayer Create(Action<IDrawingContext> painter)
        {
            Creates++; var layer = new Layer(); Layers.Add(layer);
            try { painter(null!); return layer; } catch { layer.Dispose(); throw; }
        }
    }
    private sealed class Layer : IIndependentCompositionLayer
    {
        public bool IsDisposed { get; private set; } public bool CleanupError, PauseError;
        public long Generation => 1; public Rect Bounds => new(0, 0, 20, 10); public Exception? LastCallbackError => null;
        public void Update(Rect bounds, Action<IDrawingContext> painter) => throw new NotSupportedException();
        public void SetValue(CompositionProperty<double> property, double value) { }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation) => new Handle(this);
        public void Dispose() { if (CleanupError) throw new InvalidOperationException("native cleanup"); IsDisposed = true; }
    }
    private sealed class Handle(Layer layer) : IIndependentCompositionAnimation
    {
        public bool IsCompleted => false; public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public event EventHandler? Completed { add { } remove { } }
        public void Pause() { if (layer.PauseError) throw new InvalidOperationException("pause"); IsPaused = true; }
        public void Resume() => IsPaused = false; public void Dispose() => IsCanceled = true;
    }
    private sealed class Surface : IRenderSurface, IDrawingSurfaceFeature
    {
        public Feature? Feature; public bool IsAvailable => true; public RenderSurfaceInfo Info { get; set; } = new(new Size(100, 100), 100, 100, 1, 1);
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature => Feature as T ?? this as T;
        public IDrawingSession BeginDraw() => new Frame();
        private sealed class Frame : IDrawingSession
        {
            public IDrawingContext Context { get; } = new DrawingShapePerformanceTests.ProbeContext();
            public void Dispose() { }
        }
    }
    private sealed class Host : IRenderSurfaceHost
    {
        public IRenderSurface Surface { get; } = new Surface(); public IPlatformView PlatformView => null!; public bool IsVisible => true;
        public event EventHandler? StateChanged; public event EventHandler? Frame { add { } remove { } }
        public void SetFrame(Rect rect) => Change(); public void RequestFrame() { } public void CancelFrame() { }
        public void Change() => StateChanged?.Invoke(this, EventArgs.Empty); public void Dispose() => Change();
    }
}
