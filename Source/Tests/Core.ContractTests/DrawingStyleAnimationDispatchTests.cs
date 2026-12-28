using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingStyleAnimationDispatchTests
{
    private static DrawingStyleAnimation Fade(double end = .2) => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, end) }, TimeSpan.FromSeconds(1)));
    private static DrawingStyleSheet Sheet(params DrawingStyleAnimation[] declarations) => new(new[] {
        new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), Array.Empty<DrawingStyleSetter>(), animations: declarations) });
    private static DrawingDecorationAnimation? Playback(Fixture tree) => DrawingStyleCascade.For(tree.Target).StyleDispatchPlayback;
    private static IDisposable Attach(Fixture tree, bool enabled = true, params DrawingStyleAnimation[] declarations)
    {
        DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, enabled);
        tree.Target.StyleClasses.Add("active"); return Sheet(declarations.Length == 0 ? new[] { Fade() } : declarations).Attach(tree.Target);
    }
    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    public void LateSurfaceContinuesTheSameStyleClockOnce(bool required, bool pause)
    {
        using var tree = new Fixture();
        tree.Surface.Feature = null;
        DrawingComposition.SetAnimationMode(tree.Target, required ? DrawingAnimationMode.IndependentRequired : DrawingAnimationMode.Auto);
        tree.Target.StyleClasses.Add("active");
        using var styles = Sheet(Fade()).Attach(tree.Target);
        tree.Render();
        if (required) Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        else
        {
            tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(350));
            if (pause) Playback(tree)!.Pause();
        }
        tree.Surface.Ready(tree.Feature);
        tree.Render();
        var playback = Playback(tree)!;
        Assert.AreEqual(DrawingDecorationState.Native, playback.State, playback.Reason);
        Assert.AreEqual(TimeSpan.FromMilliseconds(required ? 0 : 350), playback.Position);
        var layer = tree.Feature.Layers.Single();
        Assert.AreEqual(playback.Position, (layer.LastRequest ?? layer.Group!.Animations[0]).InitialPosition);
        Assert.AreEqual(pause, playback.IsPaused);
        tree.Surface.Ready(tree.Feature);
        tree.Render();
        Assert.AreEqual(1, tree.Feature.Creates);
    }

    [TestMethod]
    public void RevokedStyleDoesNotWakeWhenTheSurfaceBecomesReady()
    {
        using var tree = new Fixture();
        tree.Surface.Feature = null;
        using var styles = Attach(tree);
        tree.Render();
        tree.Target.StyleClasses.Remove("active");
        tree.Surface.Ready(tree.Feature);
        tree.Render();
        Assert.AreEqual(0, tree.Feature.Creates);
    }

    [TestMethod]
    public void QueuedOpacityDispatchKeepsTargetDamageBeforePublication()
    {
        using var tree = new Fixture(); tree.Render();
        using var styles = Attach(tree);
        Assert.AreEqual(DrawingDecorationState.Starting, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        Assert.IsNotNull(tree.Scene.PendingDamage, "Opacity dispatch must not dirty the root merely to queue work.");
        Assert.AreEqual(new Rect(30, 30, 70, 50), tree.Scene.PendingDamage);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Playback(tree)!.State);
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void DefaultSharedAndOptInPublicationUseOriginalTreeWithoutAppPainter(bool skia)
    {
        using var tree = new Fixture(skia: skia); using var styles = Attach(tree, false);
        tree.Render(); Assert.AreEqual(0, tree.Feature.Creates); Assert.IsTrue(tree.Scene.Animations.HasActiveAnimations);
        tree.Target.StyleClasses.Remove("active"); DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true);
        tree.Target.StyleClasses.Add("active"); Assert.IsFalse(tree.Scene.Animations.HasActiveAnimations);
        Assert.AreEqual(DrawingDecorationState.Starting, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Playback(tree)!.State, Playback(tree)!.Reason);
        Assert.AreEqual(1d, tree.Target.Opacity); Assert.AreEqual(1, tree.Feature.Creates);
        styles.Dispose(); tree.AssertHandsOver();
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.IsNull(DrawingComposition.GetStyleAnimationDispatch(tree.Target));
    }
    [TestMethod]
    public void DisableOptInAndContentMutationKeepPositionAndDoNotRepromote()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Render(); var playback = Playback(tree)!;
        tree.Now = TimeSpan.FromMilliseconds(400); DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, false);
        Assert.AreEqual(DrawingDecorationState.Shared, playback.State); Assert.AreEqual(.68, tree.Target.Opacity, 1e-9);
        DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true); tree.Render(); Assert.AreEqual(1, tree.Feature.Creates);
        tree.Now += TimeSpan.FromMilliseconds(100); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(.6, tree.Target.Opacity, 1e-9); tree.Child.Background = Brushes.Blue; tree.Render(); Assert.AreEqual(1, tree.Feature.Creates);
        tree.Target.StyleClasses.Remove("active"); Assert.IsTrue(playback.IsDisposed); Assert.AreEqual(1d, tree.Target.Opacity);
        tree.Target.StyleClasses.Add("active"); tree.Render(); Assert.AreEqual(2, tree.Feature.Creates);
        tree.Now += TimeSpan.FromMilliseconds(250); tree.Child.Background = Brushes.Red;
        Assert.AreEqual(DrawingDecorationState.Shared, Playback(tree)!.State); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    public void EntireCrossSheetWinningGroupIsQualifiedAfterCascadeNotPerRule()
    {
        using var tree = new Fixture(); using var styles = Attach(tree);
        var width = DrawingStyleAnimation.ForDouble(DrawingElement.WidthProperty,
            new(new[] { new DrawingKeyframe<double>(0, 70), new DrawingKeyframe<double>(1, 90) }, TimeSpan.FromSeconds(1)));
        using var second = Sheet(width).Attach(tree.Target); tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
        Assert.IsTrue(tree.Scene.Animations.HasActiveAnimations); Assert.IsNull(Playback(tree));
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(200)); Assert.AreEqual(.84, tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    public void QueuedSelectorWithdrawalAndNonAnimatedRemainingSheetReleaseAllOwnership()
    {
        using var tree = new Fixture(); using var baseStyle = new DrawingStyleSheet(new[] {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(), new[] { new DrawingStyleSetter(DrawingElement.OpacityProperty, .8) }) }).Attach(tree.Target);
        var styles = Attach(tree); tree.Target.StyleClasses.Remove("active"); tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Target.StyleClasses.Add("active"); tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Playback(tree)!.State);
        styles.Dispose(); tree.AssertHandsOver(); Assert.AreEqual(.8, tree.Target.Opacity);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
    }
    [TestMethod]
    public void ExplicitSessionWinsWithoutAutomaticReplacementOrPropertyOverwrite()
    {
        using var tree = new Fixture(); using var explicitSession = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Fade(.4) });
        using var styles = Attach(tree); tree.Render(); Assert.IsFalse(explicitSession.IsDisposed); Assert.IsNull(Playback(tree));
        // Changing the target's style inputs can invalidate its fixed pixels. The explicit
        // owner's same-position shared fallback must remain intact, not be replaced by CSS.
        Assert.AreEqual(DrawingDecorationState.Shared, explicitSession.State);
        Assert.AreEqual(1, tree.Scene.Decorations.ActiveCount); Assert.AreEqual(1, tree.Feature.Creates);
        explicitSession.Invalidate(); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250));
        Assert.AreEqual(.85, tree.Target.Opacity, 1e-9); Assert.IsFalse(explicitSession.IsDisposed);
    }
    [TestMethod]
    public void ExplicitReplacementOfAutomaticSessionIsNotTakenBackByStyleRefresh()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Render(); var automatic = Playback(tree)!;
        using var explicitSession = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Fade(.4) });
        tree.Render(); Assert.IsTrue(automatic.IsDisposed); Assert.IsFalse(explicitSession.IsDisposed);
        Assert.AreEqual(DrawingDecorationState.Native, explicitSession.State);
        Assert.AreEqual(2, tree.Feature.Creates); Assert.AreEqual(1, tree.Scene.Decorations.ActiveCount);
    }
    [TestMethod]
    public void EnablingOnRunningSharedStyleNeverRewindsOrPromotes()
    {
        using var tree = new Fixture(); using var styles = Attach(tree, false); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250));
        DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true); tree.Render();
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250)); Assert.AreEqual(.6, tree.Target.Opacity, 1e-9);
    }
    [TestMethod]
    public void InitiallyPausedTimelineKeepsOriginalSharedSemantics()
    {
        using var tree = new Fixture(); using var styles = Attach(tree, true, Fade().WithPaused(true)); tree.Render();
        tree.Scene.Animations.Tick(TimeSpan.FromSeconds(2)); Assert.AreEqual(1d, tree.Target.Opacity); Assert.AreEqual(0, tree.Feature.Creates);
    }
    [TestMethod]
    public void LocalContributionRemainsUntouchedAndLaterRemovalDoesNotPollNativeReadiness()
    {
        using var tree = new Fixture(); tree.Target.Opacity = .7; using var styles = Attach(tree); tree.Render();
        Assert.AreEqual(.7, tree.Target.Opacity); Assert.AreEqual(0, tree.Feature.Creates); tree.Target.ClearValue(DrawingElement.OpacityProperty);
        tree.Scene.Animations.Tick(TimeSpan.Zero); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250));
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9); Assert.AreEqual(0, tree.Feature.Creates);
    }
    [TestMethod]
    public void PendingStylesFromDrawingWaitForNextBoundaryAndCaptureCannotReenterRender()
    {
        using var tree = new Fixture(); IDisposable? styles = null;
        tree.Child.OnPaint = () => { tree.Child.OnPaint = null; styles = Attach(tree); Assert.AreEqual(0, tree.Feature.Creates); };
        try
        {
            tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
            tree.Child.OnPaint = () => { tree.Child.OnPaint = null; Assert.ThrowsExactly<InvalidOperationException>(tree.Render); };
            tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Playback(tree)!.State);
        }
        finally { styles?.Dispose(); }
    }
    [TestMethod]
    public void ReentrantCaptureCascadeChangeDoesNotRetainStaleSession()
    {
        using var tree = new Fixture(); using var styles = Attach(tree);
        tree.Child.OnPaint = () => { tree.Child.OnPaint = null; tree.Target.StyleClasses.Remove("active"); };
        tree.Render(); Assert.IsNull(Playback(tree)); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
        Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target)); Assert.AreEqual(1d, tree.Target.Opacity);
    }
    [TestMethod]
    public void DetachCancelsQueuedWorkAndNativeCompletionHoldIsNotRestarted()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Renderer.Detach(); tree.Renderer.Attach(tree.Surface); tree.Renderer.Resize(tree.Surface.Info);
        tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Target.StyleClasses.Remove("active"); tree.Target.StyleClasses.Add("active"); tree.Render();
        var playback = Playback(tree)!; tree.Now = TimeSpan.FromSeconds(2); Assert.IsTrue(playback.IsCompleted);
        tree.Target.StyleClasses.Add("unrelated"); tree.Render(); Assert.AreSame(playback, Playback(tree)); Assert.AreEqual(1, tree.Feature.Creates);
    }
    [TestMethod]
    public void HiddenBackendAndRemovalFrameFailureFallBackWithoutRepeatedNativeAttempts()
    {
        using var tree = new Fixture(); tree.Feature.Legacy = true; using var styles = Attach(tree); tree.Render();
        Assert.AreEqual(DrawingDecorationState.Shared, Playback(tree)!.State); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Feature.Legacy = false; tree.Target.StyleClasses.Add("unrelated"); tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Target.StyleClasses.Remove("active"); tree.Target.StyleClasses.Add("active"); tree.Surface.FailSubmit = true;
        Assert.ThrowsExactly<InvalidOperationException>(tree.Render); Assert.AreEqual(DrawingDecorationState.Shared, Playback(tree)!.State);
        Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Surface.FailSubmit = false; tree.Render(); Assert.AreEqual(1, tree.Feature.Creates);
    }
    [TestMethod]
    public void WinningDeclarationChangeRestartsTheWholeOwnedGroupAndLaterSiblingWithdrawsToShared()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Render(); var first = Playback(tree)!;
        using var overrideStyle = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), BindableValuePriority.StyleTrigger, animations: new[] { Fade(.6) }) }).Attach(tree.Target);
        Assert.IsTrue(first.IsDisposed); tree.Render(); Assert.AreEqual(2, tree.Feature.Creates);
        tree.Now = TimeSpan.FromMilliseconds(500);
        using var sibling = new DrawingPanel(); tree.Scene.Children.Add(sibling);
        Assert.AreEqual(DrawingDecorationState.Shared, Playback(tree)!.State); Assert.AreEqual(.8, tree.Target.Opacity, 1e-9);
        tree.Scene.Children.Remove(sibling); tree.Render(); Assert.AreEqual(2, tree.Feature.Creates);
    }
    [TestMethod]
    public void CompletedUnderlyingStyleChangeKeepsPublicationThenRuleRemovalRestoresNewBase()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Render(); tree.Now = TimeSpan.FromSeconds(2);
        using var baseStyle = new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingPanel>(),
            new[] { new DrawingStyleSetter(DrawingElement.OpacityProperty, .7) }) }).Attach(tree.Target);
        tree.Scene.Animations.Tick(TimeSpan.Zero); tree.Render();
        tree.Now += TimeSpan.FromSeconds(2); tree.Scene.Animations.Tick(TimeSpan.FromSeconds(2));
        Assert.IsTrue(Playback(tree)!.IsCompleted); Assert.AreEqual(1, tree.Feature.Creates, "Fixed forward fill must not republish on base-style changes.");
        Assert.AreEqual(.7, tree.Target.Opacity, 1e-9, "Native presentation must not rewrite the underlying model value.");
        tree.Target.StyleClasses.Remove("active"); Assert.AreEqual(.7, tree.Target.Opacity, 1e-9);
        tree.AssertHandsOver();
    }
    [TestMethod]
    public void StandardCssKeepsNativeOffloadAndPauseFallsBackAtTheCurrentPosition()
    {
        using var tree = new Fixture();
        DrawingComposition.SetPreferNativeStyleAnimations(tree.Target, true);
        var sheet = DrawingCssMotionContractTests.Compile("@keyframes fade { from { opacity:1; } to { opacity:.2; } } DrawingPanel.active { animation:fade 1s linear forwards; } DrawingPanel.paused { animation-play-state:paused; }");
        tree.Target.StyleClasses.Add("active"); using var styles = sheet.Attach(tree.Target);
        tree.Render(); Assert.AreEqual(DrawingDecorationState.Native, Playback(tree)!.State);
        tree.Now = TimeSpan.FromMilliseconds(500); tree.Target.StyleClasses.Add("paused");
        tree.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(.6, tree.Target.Opacity, 1e-8);
        Assert.AreEqual(1, tree.Feature.NativeLayers.ActiveLayerCount);
        tree.Target.StyleClasses.Remove("paused"); tree.Scene.AdvanceFrameParticipants(TimeSpan.FromMilliseconds(100));
        Assert.AreEqual(.52, tree.Target.Opacity, 1e-8); Assert.AreEqual(1, tree.Feature.Creates);
        tree.Target.StyleClasses.Remove("active"); Assert.AreEqual(1, tree.Target.Opacity, 1e-8);
    }
    [TestMethod]
    public void ExplicitSessionRemovalWakesSharedStyleOnlyAfterItReleasesOwnership()
    {
        using var tree = new Fixture(); using var explicitSession = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Fade(.4) });
        using var styles = Attach(tree); tree.Render(); Assert.AreEqual(DrawingDecorationState.Suppressed, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        explicitSession.Dispose(); tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250));
        Assert.AreEqual(.8, tree.Target.Opacity, 1e-9); Assert.AreEqual(1, tree.Feature.Creates);
    }
    [TestMethod]
    public void BindingArrivingOnNativePlaybackIsNeverClearedByStyleOrRuleWithdrawal()
    {
        using var tree = new Fixture(); using var styles = Attach(tree); tree.Render();
        using var binding = new DrawingSourceBinding(DrawingSourceReference.Self, _ => .4);
        tree.Target.SetBinding(DrawingElement.OpacityProperty, binding); tree.Scene.Animations.Tick(TimeSpan.Zero);
        Assert.AreEqual(.4, tree.Target.Opacity); Assert.AreEqual(ValueSource.Binding, tree.Target.GetValueSource(DrawingElement.OpacityProperty));
        tree.AssertHandsOver(); Assert.IsFalse(tree.Scene.Decorations.Suppresses(tree.Target));
        tree.Target.StyleClasses.Remove("active"); Assert.AreEqual(.4, tree.Target.Opacity);
    }
    [TestMethod]
    public void ExistingCompetingKeyframesAreNotOverwrittenAndOptInDoesNotInheritToChildren()
    {
        using var tree = new Fixture(); using var competitor = Fade(.4).Start(tree.Scene, tree.Target);
        using var styles = Attach(tree); tree.Render(); Assert.AreEqual(0, tree.Feature.Creates);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(250)); Assert.AreEqual(.85, tree.Target.Opacity, 1e-9);
        Assert.IsFalse(competitor.IsDisposed); Assert.IsFalse(DrawingComposition.GetPreferNativeStyleAnimations(tree.Child));
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void CommonSampleButtonsActivateGeneratedSelectorsAndWithdrawWithoutPlatformExamples(bool css)
    {
        using var tree = new Fixture(); using var page = new MicroSugar.Mxui.RenderSample.RenderSampleComposition();
        tree.Scene.Children.Add(page); page.Arrange(new Rect(0, 0, 150, 1000));
        if (css) page.AutoCssAnimation.OnClick(); else page.AutoXamlAnimation.OnClick();
        var target = (DrawingPanel)tree.Scene.Children.Last(); Assert.IsTrue(DrawingComposition.GetPreferNativeStyleAnimations(target));
        tree.Render();
        // Overlay layout is framework-owned; it can constrain the old manually arranged
        // sample bounds. Check its actual geometry instead of assuming a fixed overflow.
        var expected = tree.Scene.Decorations.AnalyzeSubtree(target).IsEligible ? DrawingDecorationState.Native : DrawingDecorationState.Shared;
        Assert.AreEqual(expected, DrawingComposition.GetStyleAnimationDispatch(target)!.State, DrawingComposition.GetStyleAnimationDispatch(target)!.Reason);
        page.ShowAutoAnimation.OnClick(); StringAssert.Contains(page.CompositionStatus.Text!, expected.ToString());
        page.RestoreSubtree.OnClick(); Assert.IsNull(DrawingComposition.GetStyleAnimationDispatch(target));
        Assert.AreEqual(1d, target.Opacity); Assert.AreEqual(0, tree.Scene.Decorations.ActiveCount);
        page.StopAutoAnimation.OnClick();
    }
    [TestMethod]
    [DataRow(false)] [DataRow(true)]
    public void SelectorsReadingAnimatedModelValuesRemainSharedOrWithdrawExistingNative(bool alreadyNative)
    {
        using var tree = new Fixture(); using var styles = Attach(tree);
        if (alreadyNative) { tree.Render(); tree.Now = TimeSpan.FromMilliseconds(500); }
        using var observer = new DrawingStyleSheet(new[] {
            new DrawingStyleRule(DrawingStyleSelector.PropertyEquals(DrawingElement.OpacityProperty, .6),
                new[] { new DrawingStyleSetter(DrawingElement.BackgroundProperty, Brushes.Blue) }) }).Attach(tree.Target);
        tree.Scene.Animations.Tick(alreadyNative ? TimeSpan.Zero : TimeSpan.FromMilliseconds(500)); tree.Render();
        Assert.AreEqual(.6, tree.Target.Opacity, 1e-9); Assert.AreSame(Brushes.Blue, tree.Target.Background);
        Assert.AreEqual(alreadyNative ? 1 : 0, tree.Feature.Creates); tree.Render(); Assert.AreEqual(0, tree.Feature.NativeLayers.ActiveLayerCount);
    }
}
