using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard Animation.PlaybackBehavior: OnlyIfVisible holds the animation while the target or an ancestor is hidden,
/// without catching up the hidden time; Always (and no setting) keeps running.</summary>
[TestClass]
public sealed class AnimationPlaybackBehaviorTests
{
    private static (DrawingScene Scene, DrawingStack Panel, DrawingButton Button, IDisposable Sheet) Mount(DrawingAnimationPlaybackBehavior? behavior)
    {
        var scene = new DrawingScene();
        var panel = new DrawingStack(); var button = new DrawingButton();
        panel.Children.Add(button); scene.Children.Add(panel);
        var animation = DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty, new DrawingDoubleKeyframeTimeline(new[]
            { new DrawingKeyframe<double>(0, 1), new DrawingKeyframe<double>(1, 0.2) }, TimeSpan.FromMilliseconds(100)));
        if (behavior is { } value) animation = animation.WithPlaybackBehavior(value);
        var rule = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"), Array.Empty<DrawingStyleSetter>(), animations: new[] { animation });
        var sheet = new DrawingStyleSheet(new[] { rule }).Attach(button);
        button.StyleClasses.Add("active");
        return (scene, panel, button, sheet);
    }

    [TestMethod]
    public void OnlyIfVisibleHoldsWhileAnAncestorIsHiddenAndResumesWithoutJumping()
    {
        var (scene, panel, button, sheet) = Mount(DrawingAnimationPlaybackBehavior.OnlyIfVisible);
        using var _ = scene; using var __ = sheet;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
        Assert.AreEqual(0.6, button.Opacity, 1e-9);
        panel.IsVisible = false;
        for (var i = 0; i < 3; i++) scene.Animations.Tick(TimeSpan.FromMilliseconds(30));
        Assert.AreEqual(0.6, button.Opacity, 1e-9, "Time stands still while hidden.");
        Assert.IsFalse(scene.Animations.HasActiveAnimations, "A hidden animation does not keep frames coming.");
        panel.IsVisible = true;
        scene.Animations.Tick(TimeSpan.FromMilliseconds(500));
        Assert.AreEqual(0.6, button.Opacity, 1e-9, "The first visible frame does not catch up the hidden time.");
        scene.Animations.Tick(TimeSpan.FromMilliseconds(10));
        Assert.AreEqual(0.52, button.Opacity, 1e-9, "Then it continues from where it stopped.");
    }

    [TestMethod]
    public void AlwaysAndUnsetKeepRunningWhileHidden()
    {
        foreach (var behavior in new DrawingAnimationPlaybackBehavior?[] { null, DrawingAnimationPlaybackBehavior.Always })
        {
            var (scene, panel, button, sheet) = Mount(behavior);
            using var _ = scene; using var __ = sheet;
            panel.IsVisible = false;
            scene.Animations.Tick(TimeSpan.FromMilliseconds(50));
            Assert.AreEqual(0.6, button.Opacity, 1e-9, $"{behavior?.ToString() ?? "unset"} keeps playing while hidden.");
        }
    }
}
