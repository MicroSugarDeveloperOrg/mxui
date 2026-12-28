using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class IndependentCompositionNegotiationTests
{
    private static IndependentDoubleAnimation[] Requests() => new[]
    {
        new IndependentDoubleAnimation(CompositionVisual.OffsetXProperty, 0, 90, TimeSpan.FromSeconds(1)),
        new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .4, TimeSpan.FromSeconds(1))
    };
    [TestMethod]
    [DataRow(CompositionEasing.EaseIn)]
    [DataRow(CompositionEasing.EaseOut)]
    [DataRow(CompositionEasing.EaseInOut)]
    public void DeclarativeOffloadRejectsApproximateCurvesWithoutChangingDirectNativeSelection(CompositionEasing easing)
    {
        var feature = new Feature(); var requests = new[]
        { new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 1, .35, TimeSpan.FromSeconds(1), easing) };
        Assert.AreEqual(IndependentCompositionRoute.Independent, IndependentCompositionSelection.Select(feature, null, requests).Route);
        var rejected = IndependentCompositionSelection.SelectExact(feature, null, requests);
        Assert.AreEqual(IndependentCompositionRoute.Shared, rejected.Route); StringAssert.Contains(rejected.Reason, "easing curve");
        using var target = new DrawingBorder { IsHitTestVisible = false };
        var declaration = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .35) }, TimeSpan.FromSeconds(1), easing: (DrawingEasing)easing));
        var plan = DrawingAnimationOffloadPlan.Analyze(new[] { declaration }, target, CompositionContentRequirements.None);
        Assert.IsTrue(plan.IsEligible); Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(feature).Route);
        feature.IndependentCapabilities = IndependentCompositionCapabilities.UiThread;
        Assert.AreEqual(IndependentCompositionRoute.Shared, plan.SelectBackend(null, feature).Route);
        feature.IndependentCapabilities = IndependentCompositionCapabilities.DedicatedGpuThread;
        Assert.AreEqual(IndependentCompositionRoute.Independent, plan.SelectBackend(feature).Route);
        Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    public void ExactEasingDeclarationsAreConservativeValidatedAndIndependentOfReadiness()
    {
        var linear = Requests(); var feature = new Feature();
        Assert.AreEqual(IndependentCompositionEasings.Linear, feature.IndependentCapabilities.ExactEasings);
        Assert.AreEqual(IndependentCompositionRoute.Independent, IndependentCompositionSelection.SelectExact(feature, null, linear).Route);
        feature.IndependentCapabilities = IndependentCompositionCapabilities.DedicatedGpuThread;
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.SelectExact(feature, null, linear,
            diagnostics: new Diagnostics { IsReady = false }).Route);
        var native = new Feature { IndependentCapabilities = IndependentCompositionCapabilities.UiThread };
        Assert.AreEqual(IndependentCompositionRoute.NativeUiThread, IndependentCompositionSelection.SelectExact(null, native, linear).Route);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionCapabilities(IndependentCompositionExecution.PlatformClock,
            IndependentCompositionProperties.All, IndependentCompositionAnimationFeatures.All, IndependentCompositionEasings.Linear, IndependentCompositionEasings.All));
        Assert.AreEqual(IndependentCompositionEasings.None, new IndependentCompositionCapabilities(IndependentCompositionExecution.PlatformClock,
            easings: IndependentCompositionEasings.EaseIn).ExactEasings);
    }
    [TestMethod]
    public void ExplicitBaselinesAreAppliedBeforeStartAndFailuresRetireTheLayer()
    {
        var feature = new Feature(); var selection = IndependentCompositionSelection.Select(feature, null, Requests());
        Assert.IsTrue(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, new[]
        { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6) }, out var playback, out var failure));
        using (playback) { Assert.IsNull(failure); Assert.AreEqual(.6, feature.Layer.Baseline); Assert.IsTrue(feature.Layer.BaselineSeenBeforeStart); }
        var failed = new Feature(); var cause = failed.Layer.SetValueFailure = new InvalidOperationException("baseline");
        Assert.IsFalse(IndependentCompositionSelection.Select(failed, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, new[]
        { new IndependentCompositionBaseline(CompositionVisual.OpacityProperty, .6) }, out _, out failure));
        Assert.AreSame(cause, failure); Assert.IsTrue(failed.Layer.IsDisposed); Assert.AreEqual(0, failed.Layer.Properties.Count);
    }
    [TestMethod]
    public void ReentrantDisposalCannotRetireTheSameHandleOrLayerTwice()
    {
        var feature = new Feature();
        IndependentCompositionSelection.Select(feature, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out _);
        feature.Layer.Handles[0].OnDispose = () => playback!.Dispose();
        playback!.Dispose();
        Assert.AreEqual(1, feature.Layer.Disposals); Assert.AreEqual(1, feature.Layer.Handles[1].Disposals);
    }
    [TestMethod]
    public void EveryDeclaredScalarEasingAndTimelineOperationIsRecognized()
    {
        var properties = new[] { CompositionVisual.OpacityProperty, CompositionVisual.OffsetXProperty, CompositionVisual.OffsetYProperty,
            CompositionVisual.ScaleXProperty, CompositionVisual.ScaleYProperty, CompositionVisual.RotationAngleProperty };
        foreach (var property in properties)
            foreach (CompositionEasing easing in Enum.GetValues<CompositionEasing>())
                Assert.IsTrue(IndependentCompositionCapabilities.PlatformClock.Supports(new(property, .2, .8,
                    TimeSpan.FromSeconds(1), easing, TimeSpan.FromSeconds(1), 3, true, true)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionCapabilities((IndependentCompositionExecution)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IndependentCompositionCapabilities(IndependentCompositionExecution.PlatformClock,
            (IndependentCompositionProperties)1024)); // First bit past the 2D set and the opt-in projection flags.
    }
    [TestMethod]
    public void NegotiationIsPureAndSnapshotsTheEntireRequestGroup()
    {
        var feature = new Feature(); var requests = Requests();
        var selection = IndependentCompositionSelection.Select(feature, null, requests);
        Assert.AreEqual(IndependentCompositionRoute.Independent, selection.Route); Assert.AreEqual(0, feature.Creates);
        requests[0] = new(CompositionVisual.OffsetYProperty, 0, 90, TimeSpan.FromSeconds(1));
        Assert.IsTrue(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out var failure));
        using (playback) { Assert.IsNull(failure); Assert.AreSame(CompositionVisual.OffsetXProperty, feature.Layer.Properties[0]); }
        Assert.AreEqual(1, feature.Creates); Assert.IsTrue(feature.Layer.IsDisposed);
    }
    [TestMethod]
    public void PartialPropertyOrTimelineCapabilitiesRejectTheWholeGroupBeforePublication()
    {
        var feature = new Feature { IndependentCapabilities = new(IndependentCompositionExecution.PlatformClock, IndependentCompositionProperties.Opacity) };
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.Select(feature, null, Requests()).Route);
        feature.IndependentCapabilities = new(IndependentCompositionExecution.PlatformClock, animationFeatures: IndependentCompositionAnimationFeatures.None,
            easings: IndependentCompositionEasings.Linear);
        var variants = new[]
        {
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 1, TimeSpan.FromSeconds(1), delay: TimeSpan.FromSeconds(1)),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 1, TimeSpan.FromSeconds(1), iterationCount: 2),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 1, TimeSpan.FromSeconds(1), autoReverse: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 1, TimeSpan.FromSeconds(1), holdFinalValue: true),
            new IndependentDoubleAnimation(CompositionVisual.OpacityProperty, 0, 1, TimeSpan.FromSeconds(1), CompositionEasing.EaseOut)
        };
        foreach (var request in variants)
            Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.Select(feature, null, new[] { request }).Route);
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.Select(feature, null, Requests(),
            requiredFeatures: IndependentCompositionAnimationFeatures.PauseResume).Route);
        Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    [DataRow(CompositionContentRequirements.Input)]
    [DataRow(CompositionContentRequirements.Semantics)]
    [DataRow(CompositionContentRequirements.Layout)]
    [DataRow(CompositionContentRequirements.PerFramePainting)]
    public void InteractiveOrDynamicContentNeverOffloads(CompositionContentRequirements content)
    {
        var feature = new Feature(); var selection = IndependentCompositionSelection.Select(feature, feature, Requests(), content);
        Assert.AreEqual(IndependentCompositionRoute.Shared, selection.Route);
        Assert.IsFalse(selection.TryStart(new Rect(0, 0, 10, 10), _ => Assert.Fail(), out var playback, out var error));
        Assert.IsNull(playback); Assert.IsNull(error); Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    public void UiLooperIsNotAdvertisedAsIndependentAndPendingTargetDoesNotBlockFallback()
    {
        var native = new Feature { IndependentCapabilities = IndependentCompositionCapabilities.UiThread };
        Assert.AreEqual(IndependentCompositionRoute.NativeUiThread, IndependentCompositionSelection.Select(native, native, Requests()).Route);
        var independent = new Feature(); var diagnostics = new Diagnostics { IsReady = false };
        Assert.AreEqual(IndependentCompositionRoute.NativeUiThread, IndependentCompositionSelection.Select(independent, native, Requests(), diagnostics: diagnostics).Route);
        diagnostics.RenderError = new NotSupportedException("driver"); diagnostics.IsReady = true;
        var failed = IndependentCompositionSelection.Select(independent, null, Requests(), diagnostics: diagnostics);
        Assert.AreEqual(IndependentCompositionRoute.Shared, failed.Route); StringAssert.Contains(failed.Reason, "driver");
        diagnostics.RenderError = null;
        Assert.AreEqual(IndependentCompositionRoute.Independent, IndependentCompositionSelection.Select(independent, native, Requests(), diagnostics: diagnostics).Route);
        Assert.AreEqual(0, independent.Creates);
    }
    [TestMethod]
    public void UndeclaredLegacyFeatureIsNotGuessedButItsDirectApiRemainsUsable()
    {
        var legacy = new Legacy();
        Assert.AreEqual(IndependentCompositionRoute.Shared, IndependentCompositionSelection.Select(legacy, null, Requests()).Route);
        using var layer = legacy.CreateLayer(new Rect(0, 0, 10, 10), _ => { }); Assert.IsFalse(layer.IsDisposed);
    }
    [TestMethod]
    public void MalformedGroupsFailBeforeNativeAllocation()
    {
        var feature = new Feature(); var requests = Requests();
        Assert.ThrowsExactly<ArgumentException>(() => IndependentCompositionSelection.Select(feature, null, Array.Empty<IndependentDoubleAnimation>()));
        Assert.ThrowsExactly<ArgumentException>(() => IndependentCompositionSelection.Select(feature, null, new[] { requests[0], requests[0] }));
        Assert.ThrowsExactly<ArgumentException>(() => IndependentCompositionSelection.Select(feature, null, new IndependentDoubleAnimation[] { null! }));
        Assert.AreEqual(0, feature.Creates);
    }
    [TestMethod]
    public void FailedSecondAnimationRetiresFirstHandleAndLayerEvenWhenCleanupThrows()
    {
        var cause = new NotSupportedException("start"); var cleanup = new InvalidOperationException("cleanup");
        var feature = new Feature(); feature.Layer.StartFailure = cause; feature.Layer.Handles[0].CleanupFailure = cleanup;
        var selection = IndependentCompositionSelection.Select(feature, null, Requests());
        Assert.IsFalse(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out var failure));
        Assert.IsNull(playback); var errors = ((AggregateException)failure!).InnerExceptions;
        Assert.AreSame(cause, errors[0]); Assert.AreSame(cleanup, errors[1]);
        Assert.IsTrue(feature.Layer.Handles[0].IsCanceled); Assert.IsTrue(feature.Layer.IsDisposed);
    }
    [TestMethod]
    public void PublicationFailurePreservesOriginalErrorWithoutRetainingAPlayback()
    {
        var cause = new InvalidOperationException("pixel budget"); var feature = new Feature { CreateFailure = cause };
        Assert.IsFalse(IndependentCompositionSelection.Select(feature, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out var error));
        Assert.IsNull(playback); Assert.AreSame(cause, error);
    }
    [TestMethod]
    public void PlaybackPausesResumesAndReleasesAllResourcesIncludingCompletedHandles()
    {
        var feature = new Feature(); var selection = IndependentCompositionSelection.Select(feature, null, Requests());
        Assert.IsTrue(selection.TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out _));
        playback!.Pause(); Assert.IsTrue(feature.Layer.Handles.All(h => h.IsPaused));
        playback.Resume(); Assert.IsTrue(feature.Layer.Handles.All(h => !h.IsPaused));
        feature.Layer.Handles[1].IsCompleted = true;
        feature.Layer.Handles[0].CleanupFailure = new InvalidOperationException("dispose");
        Assert.ThrowsExactly<InvalidOperationException>(() => playback.Dispose());
        Assert.IsTrue(playback.IsDisposed); Assert.IsTrue(feature.Layer.IsDisposed);
        Assert.IsTrue(feature.Layer.Handles.All(h => h.IsCanceled)); playback.Dispose();
    }
    [TestMethod]
    public void HostInvalidationMakesPlaybackStaleWithoutRepaintingOrAutoRecreating()
    {
        var feature = new Feature();
        IndependentCompositionSelection.Select(feature, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out _);
        using (playback)
        {
            feature.Layer.Dispose(); Assert.IsTrue(playback!.IsDisposed);
            Assert.ThrowsExactly<ObjectDisposedException>(() => playback.Pause()); Assert.AreEqual(1, feature.Creates);
        }
    }
    [TestMethod]
    public void SharedSampleReallyStartsSharedAnimationAfterNativeStartFailure()
    {
        using var scene = new DrawingScene(null); using var page = new RenderSampleComposition();
        scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 1000)); scene.OnLoaded();
        var feature = new Feature(); feature.Layer.StartFailure = new NotSupportedException("native start");
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(feature)); renderer.Resize(new(new Size(700, 1000), 700, 1000, 1, 1));
        try
        {
            page.AnimateIndependent.OnClick(); Assert.IsTrue(scene.Compositor!.HasActiveAnimations);
            StringAssert.Contains(page.CompositionStatus.Text!, "已回退共享"); StringAssert.Contains(page.CompositionStatus.Text!, "native start");
            Assert.IsTrue(feature.Layer.IsDisposed); Assert.IsTrue(feature.Layer.Handles[0].IsCanceled);
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void SharedSampleRetiresTheGroupAndFallsBackWhenPauseFails()
    {
        using var scene = new DrawingScene(null); using var page = new RenderSampleComposition();
        scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 1000)); scene.OnLoaded();
        var feature = new Feature(); feature.Layer.Handles[0].PauseFailure = new NotSupportedException("native pause");
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(feature)); renderer.Resize(new(new Size(700, 1000), 700, 1000, 1, 1));
        try
        {
            page.AnimateIndependent.OnClick(); page.PauseIndependent.OnClick();
            Assert.IsTrue(scene.Compositor!.HasActiveAnimations); StringAssert.Contains(page.CompositionStatus.Text!, "native pause");
            Assert.IsTrue(feature.Layer.IsDisposed); Assert.IsTrue(feature.Layer.Handles.All(h => h.IsCanceled));
        }
        finally { renderer.Detach(); }
    }
    [TestMethod]
    public void GroupCompletionIsOnceAndRetainsTerminalLayerUntilOwnerDisposes()
    {
        var feature = new Feature();
        Assert.IsTrue(IndependentCompositionSelection.Select(feature, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out _));
        using (playback)
        {
            var notifications = 0;
            playback!.Completed += (_, _) => throw new InvalidOperationException("observer");
            playback.Completed += (_, _) => notifications++;
            feature.Layer.Handles[0].Finish(); Assert.AreEqual(0, notifications); Assert.IsFalse(playback.IsCompleted);
            feature.Layer.Handles[1].Finish(); Assert.AreEqual(1, notifications); Assert.IsTrue(playback.IsCompleted);
            feature.Layer.Handles[1].Finish(); Assert.AreEqual(1, notifications); Assert.IsFalse(feature.Layer.IsDisposed);
        }
        Assert.IsTrue(feature.Layer.IsDisposed); Assert.IsTrue(playback!.IsCompleted);
        Assert.IsTrue(feature.Layer.Handles.All(handle => handle.IsCanceled));
    }
    [TestMethod]
    public void CancelDoesNotRaiseNormalCompletion()
    {
        var feature = new Feature();
        IndependentCompositionSelection.Select(feature, null, Requests()).TryStart(new Rect(0, 0, 10, 10), _ => { }, out var playback, out _);
        var notifications = 0; playback!.Completed += (_, _) => notifications++;
        playback.Dispose(); foreach (var handle in feature.Layer.Handles) handle.Finish();
        Assert.AreEqual(0, notifications); Assert.IsFalse(playback.IsCompleted);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void SampleAutomaticallyReleasesTransientDecorationIncludingSynchronousCompletion(bool synchronous)
    {
        using var scene = new DrawingScene(null); using var page = new RenderSampleComposition();
        scene.Children.Add(page); scene.Arrange(new Rect(0, 0, 700, 1000)); scene.OnLoaded();
        var feature = new Feature();
        if (synchronous) foreach (var handle in feature.Layer.Handles) handle.IsCompleted = true;
        var renderer = scene.CreateRenderer(); renderer.Attach(new Surface(feature)); renderer.Resize(new(new Size(700, 1000), 700, 1000, 1, 1));
        try
        {
            page.AnimateIndependent.OnClick();
            if (!synchronous)
            {
                feature.Layer.Handles[0].Finish(); Assert.IsFalse(feature.Layer.IsDisposed);
                feature.Layer.Handles[1].Finish();
            }
            Assert.IsTrue(feature.Layer.IsDisposed); Assert.IsTrue(feature.Layer.Handles.All(handle => handle.IsCanceled));
            StringAssert.Contains(page.CompositionStatus.Text!, "临时图层及动画资源已移除");
            Assert.AreEqual(1, feature.Layer.Disposals);
        }
        finally { renderer.Detach(); }
    }
    private sealed class Feature : IRenderSurfaceIndependentCompositionFeature, IRenderSurfaceNativeCompositionFeature, IIndependentCompositionCapabilitiesProvider
    {
        public string Backend => "declared test";
        public IndependentCompositionCapabilities IndependentCapabilities { get; set; } = IndependentCompositionCapabilities.PlatformClock;
        public readonly Layer Layer = new(); public int Creates; public Exception? CreateFailure;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter)
        { Creates++; if (CreateFailure is not null) throw CreateFailure; return Layer; }
    }
    private sealed class Legacy : IRenderSurfaceIndependentCompositionFeature
    {
        public string Backend => "legacy";
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => new Layer();
    }
    private sealed class Layer : IIndependentCompositionLayer
    {
        public bool IsDisposed { get; private set; } public long Generation => 1;
        public Rect Bounds => new(0, 0, 10, 10); public Exception? LastCallbackError => null;
        public Exception? StartFailure, SetValueFailure; public double? Baseline; public bool BaselineSeenBeforeStart;
        public int Disposals; public List<CompositionProperty<double>> Properties = new();
        public readonly Handle[] Handles = { new(), new() };
        public void Update(Rect bounds, Action<IDrawingContext> painter) { }
        public void SetValue(CompositionProperty<double> property, double value) { if (SetValueFailure is not null) throw SetValueFailure; Baseline = value; }
        public IIndependentCompositionAnimation StartAnimation(IndependentDoubleAnimation animation)
        { if (Properties.Count == 1 && StartFailure is not null) throw StartFailure; BaselineSeenBeforeStart = Baseline.HasValue; Properties.Add(animation.Property); return Handles[Properties.Count - 1]; }
        public void Dispose() { Disposals++; IsDisposed = true; }
    }
    private sealed class Handle : IIndependentCompositionAnimation
    {
        public bool IsCompleted { get; set; } public bool IsCanceled { get; private set; } public bool IsPaused { get; private set; }
        public Exception? CleanupFailure, PauseFailure; public Action? OnDispose; public int Disposals; public event EventHandler? Completed;
        public void Finish() { IsCompleted = true; Completed?.Invoke(this, EventArgs.Empty); }
        public void Pause() { if (PauseFailure is not null) throw PauseFailure; IsPaused = true; } public void Resume() => IsPaused = false;
        public void Dispose() { if (IsCanceled) return; IsCanceled = true; Disposals++; Completed = null; OnDispose?.Invoke(); if (CleanupFailure is not null) throw CleanupFailure; }
    }
    private sealed class Diagnostics : IRenderSurfaceIndependentCompositionDiagnosticsFeature
    { public string Backend => "diagnostic test"; public bool IsReady { get; set; } public Exception? RenderError { get; set; } public long PresentedFrames => 0; }
    private sealed class Surface(Feature feature) : IRenderSurface, IDrawingSurfaceFeature
    {
        public bool IsAvailable => true; public RenderSurfaceInfo Info { get; } = new(new Size(700, 1000), 700, 1000, 1, 1);
        public TFeature? GetFeature<TFeature>() where TFeature : class, IRenderSurfaceFeature => this as TFeature ?? feature as TFeature;
        public IDrawingSession BeginDraw() => throw new NotSupportedException("This fallback contract does not paint.");
    }
}
