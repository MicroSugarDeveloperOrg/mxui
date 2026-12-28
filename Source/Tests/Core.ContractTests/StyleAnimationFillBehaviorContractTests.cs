using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// 样式动画的<b>终值释放时机</b>护栏。
///
/// <para>
/// 锁的命题：<b>动画规则撤销后，属性必须显示最新的样式/资源目标</b>。
/// <c>DrawingAnimationHandle</c> 的语义是"完成即保持终值，直到 Dispose"
/// （与 WPF 等 XAML 框架的 FillBehavior 一致，本身没错）。显式关键帧仍使用声明的终点，
/// 不能把它当成自动趋向新样式目标的 transition；规则撤销时则必须释放 Animation
/// 贡献，使 Style/Theme 的最新值重新可见。
/// </para>
///
/// <para>
/// 同时验证不改底层值时不会反复重启动画，避免时钟无法停止。
/// </para>
/// </summary>
[TestClass]
public class StyleAnimationFillBehaviorContractTests
{
    private static DrawingStyleAnimation OpacityAnimation(double from, double to, int milliseconds)
        => DrawingStyleAnimation.ForDouble(DrawingElement.OpacityProperty,
            new DrawingDoubleKeyframeTimeline(new[]
            {
                new DrawingKeyframe<double>(0, from),
                new DrawingKeyframe<double>(1, to)
            }, TimeSpan.FromMilliseconds(milliseconds)));

    private static void RunToCompletion(DrawingScene scene, int ticks = 20, int stepMs = 20)
    {
        for (var i = 0; i < ticks; i++) scene.Animations.Tick(TimeSpan.FromMilliseconds(stepMs));
    }

    [TestMethod]
    public void 新增底层样式不改写显式关键帧且规则撤销后恢复底层值()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.StyleClasses.Add("active");

        var animated = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { OpacityAnimation(1, 0.2, 100) });
        using var sheet = new DrawingStyleSheet(new[] { animated }).Attach(button);

        RunToCompletion(scene);
        Assert.AreEqual(0.2d, button.Opacity, 1e-12, "动画应停在终值。");
        Assert.IsFalse(scene.Animations.HasActiveAnimations, "时钟应已判定完成。");

        // 关键：新加一条更高层级的普通样式规则（模拟换主题 / 改设计令牌）。
        using var themed = new DrawingStyleSheet(new[]
        {
            new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(),
                new[] { new DrawingStyleSetter(DrawingElement.OpacityProperty, 0.8d) },
                BindableValuePriority.Style)
        }).Attach(button);

        // A fixed keyframe endpoint (0.2) is not a transition to the new style
        // target. Re-evaluation must preserve the explicit timeline; withdrawing
        // its rule must reveal the new underlying style (0.8), not the old 1.0.
        Assert.AreEqual(.2, button.Opacity, 1e-12, "底层值改变的这一刻也不得闪回起点。");
        Assert.IsFalse(scene.Animations.HasActiveAnimations, "固定终值不得因基值改变而重播。");
        RunToCompletion(scene);

        Assert.AreEqual(0.2d, button.Opacity, 1e-12, "显式关键帧的终点仍为 0.2，而非自动改写为样式值。");
        Assert.AreEqual(0.8d, button.GetValueWithoutAnimation(DrawingElement.OpacityProperty));
        button.StyleClasses.Remove("active");
        RunToCompletion(scene);
        Assert.AreEqual(0.8d, button.Opacity, 1e-12, "撤销动画规则必须显示最新的底层样式值。");
    }

    [TestMethod]
    public void 动画播完后仍停在终值时不应反复重启动画()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.StyleClasses.Add("active");

        var animated = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { OpacityAnimation(1, 0.2, 100) });
        using var sheet = new DrawingStyleSheet(new[] { animated }).Attach(button);
        RunToCompletion(scene);

        var before = button.Opacity;
        // 只推进时钟、不改任何目标：底层值没变，不该重启动画（否则动画会永不停止）。
        RunToCompletion(scene, ticks: 5, stepMs: 20);
        RunToCompletion(scene, ticks: 5, stepMs: 20);

        Assert.AreEqual(before, button.Opacity, 1e-12,
            "底层目标没变时不得重启动画 —— 否则每帧重启，动画永远播不完。");
    }

    [TestMethod]
    public void 规则不再命中后必须让位给普通样式值()
    {
        using var scene = new DrawingScene();
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.StyleClasses.Add("active");

        var animated = new DrawingStyleRule(DrawingStyleSelector.ForClass("active"),
            Array.Empty<DrawingStyleSetter>(), animations: new[] { OpacityAnimation(1, 0.2, 100) });
        using var sheet = new DrawingStyleSheet(new[]
        {
            animated,
            new DrawingStyleRule(DrawingStyleSelector.Any,
                new[] { new DrawingStyleSetter(DrawingElement.OpacityProperty, 1d) })
        }).Attach(button);

        RunToCompletion(scene);
        Assert.AreEqual(0.2d, button.Opacity, 1e-12, "动画优先于普通 Style。");

        // 移出 hover：规则不再命中，动画句柄应被释放，普通 Style 值回归。
        button.StyleClasses.Remove("active");
        RunToCompletion(scene, ticks: 2, stepMs: 20);

        Assert.AreEqual(1d, button.Opacity, 1e-12,
            $"规则不再命中时应回到普通 Style 值，实际 {button.Opacity}。" +
            $"（来源 {button.GetValueSource(DrawingElement.OpacityProperty)}）");
        Assert.IsFalse(scene.Animations.HasActiveAnimations);
    }
}
