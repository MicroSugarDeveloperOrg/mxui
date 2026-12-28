using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingAnimationModeTests
{
    private static DrawingStyleAnimation Fade() => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) }, TimeSpan.FromSeconds(1)));
    private static IDisposable Attach(Fixture tree, DrawingAnimationMode mode, params DrawingStyleAnimation[] declarations)
    {
        DrawingComposition.SetAnimationMode(tree.Target, mode);
        tree.Target.StyleClasses.Add("active");
        return new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: declarations.Length == 0 ? new[] { Fade() } : declarations) }).Attach(tree.Target);
    }
    private static DrawingStyleAnimationDispatchInfo Info(Fixture tree) => DrawingComposition.GetStyleAnimationDispatch(tree.Target)!;
    private static DrawingDecorationAnimation Playback(Fixture tree) => DrawingStyleCascade.For(tree.Target).StyleDispatchPlayback!;

    [TestMethod]
    public void ExplicitSharedOverridesLegacyOptInEvenWhenEqualToDefault()
    {
        using var tree = new Fixture();
        Assert.AreEqual(DrawingAnimationMode.Shared, DrawingComposition.GetAnimationMode(tree.Target));
        DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true);
        Assert.AreEqual(DrawingAnimationMode.Auto, DrawingComposition.GetAnimationMode(tree.Target));
        using var styles = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { Fade() }) }).Attach(tree.Target);
        tree.Render(); tree.Now = TimeSpan.FromMilliseconds(250);
        // Exercise SetValue as used by generated bindings, not only the convenience setter.
        tree.Target.SetValue(DrawingComposition.AnimationModeProperty, DrawingAnimationMode.Shared);
        Assert.AreEqual(DrawingAnimationMode.Shared, Info(tree).Mode);
        Assert.AreEqual(DrawingDecorationState.Shared, Info(tree).State);
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
        tree.AssertHandsOver();
        tree.Target.ClearValue(DrawingComposition.AnimationModeProperty);
        Assert.AreEqual(DrawingAnimationMode.Auto, DrawingComposition.GetAnimationMode(tree.Target));
        tree.Render(); Assert.AreEqual(1, tree.Feature.Creates, "Relaxing policy must not promote an active shared group.");
        DrawingComposition.SetAnimationMode(tree.Target, (DrawingAnimationMode)99);
        Assert.AreEqual(DrawingAnimationMode.Auto, DrawingComposition.GetAnimationMode(tree.Target), "Invalid enum values follow bindable-property validation and must not be installed.");
    }

    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void RequiredRunsIndependentlyThenRejectsContentChangesWithoutSharedPlayback(bool skia)
    {
        using var tree = new Fixture(skia: skia); using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Info(tree).State, Info(tree).Reason);
        Assert.AreEqual(DrawingAnimationMode.Shared, DrawingComposition.GetAnimationMode(tree.Child), "Execution policy is not inherited by descendants.");
        Assert.AreEqual(IndependentCompositionRoute.Independent, Info(tree).Route);
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        tree.Now = TimeSpan.FromMilliseconds(400); tree.Child.Background = Brushes.Blue;
        Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State, Info(tree).Reason);
        tree.AssertHandsOver();
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Scene.Animations.Tick(TimeSpan.FromSeconds(1)); Assert.AreEqual(1d, tree.Target.Opacity);
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        tree.Render(); Assert.AreEqual(1, tree.Feature.Creates);
        tree.Renderer.Detach(); Assert.AreEqual(0, tree.Scene.Decorations.ActiveCount);
    }

    [TestMethod]
    public void RequiredRejectsWholeMixedGroupWithoutChangingBaseValues()
    {
        using var tree = new Fixture();
        var width = DrawingStyleAnimation.ForDouble(DrawingElement.WidthProperty,
            new(new[] { new DrawingKeyframe<double>(0, 70), new DrawingKeyframe<double>(1, 90) }, TimeSpan.FromSeconds(1)));
        using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired, Fade(), width);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State, Info(tree).Reason);
        Assert.AreEqual(0, tree.Feature.Creates); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        Assert.AreEqual(1d, tree.Target.Opacity); Assert.AreEqual(ValueSource.Default, tree.Target.GetValueSource(DrawingElement.WidthProperty));
        tree.Target.StyleClasses.Remove("active"); Assert.IsNull(DrawingComposition.GetStyleAnimationDispatch(tree.Target));
    }

    [TestMethod]
    public void AutoHandoffKeepsPositionAndStrictModeNeverPromotesActiveSharedPlayback()
    {
        using var tree = new Fixture(); using var styles = Attach(tree, DrawingAnimationMode.Auto);
        tree.Render(); tree.Now = TimeSpan.FromMilliseconds(400); tree.Child.Background = Brushes.Blue;
        Assert.AreEqual(DrawingDecorationState.Shared, Info(tree).State); Assert.AreEqual(.68, tree.Target.Opacity, 1e-9);
        DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State);
        Assert.AreEqual(1d, tree.Target.Opacity); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        Assert.AreEqual(1, tree.Feature.Creates);
        DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Shared);
        Assert.AreEqual(DrawingDecorationState.Shared, Info(tree).State);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250)); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
    }

    [TestMethod]
    public void SharedToAutoDoesNotRestartOrRepublishAndRequiredCanBeReactivated()
    {
        using var tree = new Fixture(); using var styles = Attach(tree, DrawingAnimationMode.Shared);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250));
        DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Auto); tree.Render();
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9); Assert.AreEqual(0, tree.Feature.Creates);
        DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State); Assert.AreEqual(1d, tree.Target.Opacity);
        tree.Target.StyleClasses.Remove("active"); tree.Target.StyleClasses.Add("active"); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Native, Info(tree).State, Info(tree).Reason);
    }

    [TestMethod]
    public void RequiredDoesNotUseNativeUiThreadOrMutateBackendSelection()
    {
        using var tree = new Fixture();
        var ui = new UiFeature(tree.Feature);
        var surface = new Surface(tree.Surface, ui);
        tree.Renderer.Detach(); tree.Renderer.Attach(surface); tree.Renderer.Resize(surface.Info);
        using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State, Info(tree).Reason);
        Assert.AreEqual(0, tree.Feature.Creates); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        tree.Target.StyleClasses.Remove("active"); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Auto);
        tree.Target.StyleClasses.Add("active"); tree.Render();
        Assert.AreEqual(IndependentCompositionRoute.NativeUiThread, Info(tree).Route, Info(tree).Reason);
    }

    [TestMethod]
    public void RequiredRejectsSubmitFailureAndDisabledMotionDoesNotBecomeAnError()
    {
        TestSnapshots.RequireBackend();
        using var tree = new Fixture(); using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired);
        tree.Surface.FailSubmit = true;
        Assert.ThrowsExactly<InvalidOperationException>(tree.Render);
        Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State);
        Assert.IsNotNull(Info(tree).LastError); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Surface.FailSubmit = false; tree.Target.IsReducedMotionPreferred = true; tree.Render();
        Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations); Assert.AreEqual(1d, tree.Target.Opacity);
    }

    [TestMethod]
    [DataRow("@keyframes a { from { opacity:0; } to { opacity:1; } } DrawingPanel { animation:a 1s linear infinite both; }")]
    [DataRow("@keyframes a { from { width:10; } to { width:40; } } DrawingPanel { animation:a 1s linear both; }")]
    [DataRow("DrawingPanel { opacity:.2; transition:opacity 1s linear; } DrawingPanel.changed { opacity:.8; }")]
    public void RequiredCssCannotSilentlyFallBackToSharedFrames(string css)
    {
        using var tree = new Fixture(); tree.Scene.OnLoaded(); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.IndependentRequired);
        using var styles = DrawingCssMotionContractTests.Compile(css + " DrawingPanel.off { animation:none; transition:none; }").Attach(tree.Target);
        tree.Target.StyleClasses.Add("changed"); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State, Info(tree).Reason);
        var opacity = tree.Target.Opacity; var width = tree.Target.Width;
        tree.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(500)); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(opacity, tree.Target.Opacity); Assert.AreEqual(width, tree.Target.Width);
        Assert.AreEqual(0, tree.Feature.Creates); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        tree.Target.StyleClasses.Add("off"); tree.Render();
        var withdrawn = DrawingComposition.GetStyleAnimationDispatch(tree.Target);
        Assert.IsNull(withdrawn, "Withdrawing all motion must clear a previous rejection: " + withdrawn?.Reason);
    }

    [TestMethod]
    public void CssIndependentHandoffConsumesOnlyTimeAfterPolicyChange()
    {
        using var tree = new Fixture(); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.IndependentRequired);
        using var styles = DrawingCssMotionContractTests.Compile("@keyframes a { from { opacity:1; } to { opacity:.2; } } DrawingPanel { animation:a 1s linear both; }").Attach(tree.Target);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Info(tree).State, Info(tree).Reason);
        tree.Now = TimeSpan.FromMilliseconds(400); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Shared);
        Assert.AreEqual(.68, tree.Target.Opacity, 1e-9);
        tree.Now += TimeSpan.FromMilliseconds(50);
        tree.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(8));
        Assert.AreEqual(.64, tree.Target.Opacity, 1e-9, "The host delta can include the entire independent interval.");
        tree.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(50)); Assert.AreEqual(.6, tree.Target.Opacity, 1e-9);
    }

    [TestMethod]
    public void CssRelaxingRejectedPolicyDoesNotConsumeIdleTime()
    {
        using var tree = new Fixture(); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.IndependentRequired);
        using var styles = DrawingCssMotionContractTests.Compile("@keyframes a { from { opacity:1; } to { opacity:.2; } } DrawingPanel { animation:a 1s linear infinite both; }").Attach(tree.Target);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State);
        tree.Now = TimeSpan.FromSeconds(100); DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Shared);
        tree.Now += TimeSpan.FromMilliseconds(50); tree.Scene.AdvanceFrameParticipants(TimeSpan.FromSeconds(100));
        Assert.AreEqual(.96, tree.Target.Opacity, 1e-9);
    }

    [TestMethod]
    public void StrictPolicyCancelsPropertyTransitionsImmediatelyAndKeepsTheirBaseValues()
    {
        using var scene = new DrawingScene(null); scene.OnLoaded();
        using var target = new DrawingPanel { Transitions = new Transitions {
            new DoubleTransition { Property = DrawingElement.OpacityProperty, Duration = TimeSpan.FromSeconds(1) } } };
        scene.Children.Add(target); target.Opacity = .2;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(500)); Assert.AreEqual(.6, target.Opacity, 1e-9);
        DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.IndependentRequired);
        Assert.AreEqual(.2, target.Opacity, 1e-9); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        target.Opacity = .7; scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(.7, target.Opacity, 1e-9); Assert.IsFalse(scene.Animations.HasActiveAnimations);
        DrawingComposition.SetAnimationMode(target, DrawingAnimationMode.Shared); target.Opacity = .3;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(500)); Assert.AreEqual(.5, target.Opacity, 1e-9);
    }

    [TestMethod]
    public void StrictPolicyPreservesLocalValuesAndAReentrantPolicyChangeDuringCapture()
    {
        using var tree = new Fixture(); tree.Target.Opacity = .7;
        using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Rejected, Info(tree).State);
        Assert.AreEqual(.7, tree.Target.Opacity); Assert.AreEqual(ValueSource.Local, tree.Target.GetValueSource(DrawingElement.OpacityProperty));
        tree.Target.StyleClasses.Remove("active"); tree.Target.ClearValue(DrawingElement.OpacityProperty);
        tree.Child.OnPaint = () =>
        {
            tree.Child.OnPaint = null;
            DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Shared);
        };
        tree.Target.StyleClasses.Add("active"); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Shared, Info(tree).State, Info(tree).Reason);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250)); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
    }

    [TestMethod]
    public void ModePropertyHasStaticXamlAndCssCompilation()
    {
        var context = Path.GetTempFileName();
        try
        {
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Append(typeof(DrawingElement).Assembly.Location).Append(typeof(BindableObject).Assembly.Location).Distinct();
            File.WriteAllLines(context, references.Select(path => "R|" + path));
            var xaml = BuiltInCompilerMetadataContractTests.Compile("""
                <DrawingPanel xmlns="http://www.microsugar.com/mxui" DrawingComposition.AnimationMode="IndependentRequired" DrawingComposition.Rasterization="CachedPixels"/>
                """, discoveryContext: context);
            Assert.AreEqual(0, xaml.Code, xaml.Errors); StringAssert.Contains(xaml.Generated, "AnimationModeProperty");
            StringAssert.Contains(xaml.Generated, "RasterizationProperty");
            foreach (var value in new[] { "Exact", "CachedPixels", "cached-pixels" })
            {
                var css = BuiltInCompilerMetadataContractTests.Compile("DrawingPanel { DrawingComposition.Rasterization: " + value + "; }", extension: ".mxcss", discoveryContext: context);
                Assert.AreEqual(0, css.Code, css.Errors); StringAssert.Contains(css.Generated, "RasterizationProperty");
            }
            var wrapper = "mxui-enum-" + Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("global::MicroSugar.Mxui.DrawControls.DrawingAnimationMode")).ToLowerInvariant();
            foreach (var value in new[] { "Shared", "auto", "IndependentRequired", "independent-required", wrapper + "(IndependentRequired)" })
            {
                var css = BuiltInCompilerMetadataContractTests.Compile("DrawingPanel { DrawingComposition.AnimationMode: " + value + "; }", extension: ".mxcss", discoveryContext: context);
                Assert.AreEqual(0, css.Code, css.Errors); StringAssert.Contains(css.Generated, "DrawingAnimationMode.");
            }
            foreach (var value in new[] { "123", "UnknownMode" })
                Assert.AreNotEqual(0, BuiltInCompilerMetadataContractTests.Compile("DrawingPanel { DrawingComposition.AnimationMode: " + value + "; }", extension: ".mxcss", discoveryContext: context).Code);
        }
        finally { File.Delete(context); }
    }

    private sealed class Surface(IRenderSurface inner, IRenderSurfaceFeature feature) : IRenderSurface
    {
        public bool IsAvailable => inner.IsAvailable;
        public RenderSurfaceInfo Info => inner.Info;
        public T? GetFeature<T>() where T : class, IRenderSurfaceFeature
        {
            if (feature is T selected) return selected;
            if (typeof(T) == typeof(IRenderSurfaceIndependentCompositionFeature)) return null;
            return inner.GetFeature<T>();
        }
    }
    private sealed class UiFeature(DrawingSubtreeSnapshotTests.Feature inner) : IRenderSurfaceNativeCompositionFeature,
        IIndependentCompositionCapabilitiesProvider, INativeCompositionLayerRegistryProvider
    {
        public string Backend => "UI-thread test feature";
        public IndependentCompositionCapabilities IndependentCapabilities => IndependentCompositionCapabilities.UiThread;
        public NativeCompositionLayerRegistry NativeLayers => inner.NativeLayers;
        public IIndependentCompositionLayer CreateLayer(Rect bounds, Action<IDrawingContext> painter) => inner.CreateLayer(bounds, painter);
    }
}
