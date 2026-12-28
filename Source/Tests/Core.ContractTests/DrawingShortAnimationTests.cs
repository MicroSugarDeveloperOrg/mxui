using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Composition;
using Fixture = MicroSugar.Mxui.ContractTests.DrawingSubtreeSnapshotTests.Fixture;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Auto leaves feedback of up to 0.3 seconds to the shared scene clock, because a layer would only start it later.</summary>
[TestClass]
public sealed class DrawingShortAnimationTests
{
    private static DrawingStyleAnimation Fade(int milliseconds, int delay = 0, int repeat = 1, bool reverse = false) => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
        new(new[] { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, .2) }, TimeSpan.FromMilliseconds(milliseconds),
            TimeSpan.FromMilliseconds(delay), repeat, reverse));
    private static DrawingStyleAnimation Move(int milliseconds) => DrawingStyleAnimation.ForTransform(DrawingElement.RenderTransformProperty,
        new(new[] { new DrawingKeyframe<DrawingTransform>(0, DrawingTransform.Identity), new DrawingKeyframe<DrawingTransform>(1, DrawingTransform.Translation(20, 10)) },
            TimeSpan.FromMilliseconds(milliseconds)));
    private static IDisposable Attach(Fixture tree, DrawingAnimationMode mode, params DrawingStyleAnimation[] declarations)
    {
        DrawingComposition.SetAnimationMode(tree.Target, mode);
        tree.Target.StyleClasses.Add("active");
        return new DrawingStyleSheet(new[] { new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: declarations) }).Attach(tree.Target);
    }
    private static void AssertShared(Fixture tree)
    {
        var info = DrawingComposition.GetStyleAnimationDispatch(tree.Target)!;
        Assert.AreEqual(DrawingDecorationState.Shared, info.State, info.Reason);
        StringAssert.Contains(info.Reason, "0.3 seconds");
        Assert.AreEqual(0, tree.Feature.Creates, "A short animation must not create a layer.");
        Assert.IsTrue(tree.Scene.Animations.HasActiveAnimations);
    }
    private static void AssertIndependent(Fixture tree)
    {
        var info = DrawingComposition.GetStyleAnimationDispatch(tree.Target)!;
        Assert.AreEqual(DrawingDecorationState.Native, info.State, info.Reason);
        Assert.AreEqual(1, tree.Feature.Creates);
    }

    [TestMethod]
    [DataRow(300, 0, 1, false, true, DisplayName = "0.3 seconds")]
    [DataRow(301, 0, 1, false, false, DisplayName = "Just above")]
    [DataRow(300, 1000, 1, false, true, DisplayName = "The delay does not count")]
    [DataRow(100, 0, 3, false, true, DisplayName = "Three short rounds")]
    [DataRow(100, 0, 4, false, false, DisplayName = "Repeats count")]
    [DataRow(200, 0, 1, true, false, DisplayName = "The way back counts")]
    public void AutoDecidesByThePlayedTime(int milliseconds, int delay, int repeat, bool reverse, bool shared)
    {
        using var tree = new Fixture();
        using var styles = Attach(tree, DrawingAnimationMode.Auto, Fade(milliseconds, delay, repeat, reverse));
        tree.Render();
        if (shared) AssertShared(tree); else AssertIndependent(tree);
    }

    [TestMethod]
    public void EndlessPlaybackIsNeverShort()
        => Assert.IsNull(DrawingShortAnimation.SharedReason(DrawingAnimationMode.Auto, new[] { Fade(100, repeat: 0) }));

    [TestMethod]
    public void ShortPlaybackStartsAtOnceAndEndsOnTheSharedClock()
    {
        using var tree = new Fixture();
        using var styles = Attach(tree, DrawingAnimationMode.Auto, Fade(200));
        AssertShared(tree); // Without waiting for a frame that prepares a layer.
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.6, tree.Target.Opacity, 1e-9);
        tree.Scene.Animations.Tick(TimeSpan.FromMilliseconds(100)); Assert.AreEqual(.2, tree.Target.Opacity, 1e-9);
        Assert.AreEqual(0, tree.Feature.Creates);
    }

    [TestMethod]
    [DataRow(150, 300, true)]
    [DataRow(150, 600, false)]
    public void TheLongestAnimationDecidesForTheWholeGroup(int fade, int move, bool shared)
    {
        using var tree = new Fixture(); tree.Feature.Groups = IndependentCompositionGroupGuarantees.ExactTranslation;
        using var styles = Attach(tree, DrawingAnimationMode.Auto, Fade(fade), Move(move));
        tree.Render();
        if (shared) AssertShared(tree); else AssertIndependent(tree);
    }

    [TestMethod]
    public void IndependentRequiredIgnoresTheLimit()
    {
        using var tree = new Fixture();
        using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired, Fade(100));
        tree.Render(); AssertIndependent(tree);
    }

    [TestMethod]
    public void RelaxingAWaitingRequiredAnimationToAutoWithdrawsTheRequest()
    {
        using var tree = new Fixture();
        using var styles = Attach(tree, DrawingAnimationMode.IndependentRequired, Fade(100));
        Assert.AreEqual(DrawingDecorationState.Starting, DrawingComposition.GetStyleAnimationDispatch(tree.Target)!.State);
        DrawingComposition.SetAnimationMode(tree.Target, DrawingAnimationMode.Auto);
        tree.Render(); AssertShared(tree);
    }

    [TestMethod]
    public void SessionsStartedWithAModeFollowTheSameRule()
    {
        using var tree = new Fixture(); tree.Render();
        using (var session = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Fade(300) }, DrawingAnimationMode.Auto))
        {
            Assert.AreEqual(DrawingDecorationState.Shared, session.State); StringAssert.Contains(session.Reason, "0.3 seconds");
            Assert.AreEqual(0, tree.Feature.Creates);
        }
        // The overload with a decoration mode has no duration policy.
        using var explicitly = tree.Scene.Decorations.StartSubtree(tree.Target, new[] { Fade(300) });
        Assert.AreNotEqual(DrawingDecorationState.Shared, explicitly.State, explicitly.Reason); Assert.AreEqual(1, tree.Feature.Creates);
    }

    [TestMethod]
    [DataRow(30, 1, 10000, true, DisplayName = "Settles early")]
    [DataRow(3, .75, 10000, false, DisplayName = "Settles late")]
    [DataRow(3, .75, 300, true, DisplayName = "Cut off in time")]
    public void SpringsAreJudgedByTheTimeTheySettle(double frequency, double damping, int maximum, bool shared)
    {
        var parameters = new MicroSugar.Mxui.Animations.SpringParameters(frequency, damping, maximumDuration: TimeSpan.FromMilliseconds(maximum));
        var spring = DrawingStyleAnimation.ForSpringTransition(new(CompositionVisual.OpacityProperty, 1, .3, parameters, 0, TimeSpan.FromSeconds(1), true));
        Assert.AreEqual(shared, DrawingShortAnimation.SharedReason(DrawingAnimationMode.Auto, new[] { spring }) is not null);
        Assert.IsNull(DrawingShortAnimation.SharedReason(DrawingAnimationMode.IndependentRequired, new[] { spring }));
    }
}
