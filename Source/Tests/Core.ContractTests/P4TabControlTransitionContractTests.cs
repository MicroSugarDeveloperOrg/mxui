using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>P4: TabControl content transitions (Fade / Slide; None keeps the instant switch).</summary>
[TestClass]
public class P4TabControlTransitionContractTests
{
    private static (DrawingScene Scene, IDisposable Styles, DrawingTabControl Tabs, DrawingElement Host) Create(TabTransitionEffect effect)
    {
        var scene = new DrawingScene(); var styles = AntDesignStyles.Attach(scene);
        var tabs = new DrawingTabControl { ItemsSource = new[] { "one", "two", "three" }, SelectedIndex = 0, TransitionEffect = effect };
        scene.Children.Add(tabs); scene.Arrange(new Rect(0, 0, 400, 300)); tabs.Arrange(new Rect(0, 0, 400, 300)); scene.OnLoaded(); scene.UpdateLayout();
        return (scene, styles, tabs, tabs.TemplateNameScope!.Get<DrawingElement>("PART_SelectedContentHost"));
    }

    [TestMethod]
    public void NoneSwitchesInstantly()
    {
        var (scene, styles, tabs, host) = Create(TabTransitionEffect.None);
        using (scene) using (styles) using (tabs)
        {
            tabs.SelectedIndex = 1;
            Assert.AreNotEqual(ValueSource.Animation, host.GetValueSource(DrawingElement.OpacityProperty));
            Assert.AreEqual(1, host.Opacity);
        }
    }

    [TestMethod]
    public void FadeAndSlideAnimateTheIncomingContent()
    {
        var (scene, styles, tabs, host) = Create(TabTransitionEffect.Fade);
        using (scene) using (styles) using (tabs)
        {
            tabs.SelectedIndex = 1;
            Assert.AreEqual(ValueSource.Animation, host.GetValueSource(DrawingElement.OpacityProperty), "Fade animates the opacity.");
            Assert.IsTrue(host.Opacity < 0.01, "It starts transparent.");
            Assert.IsTrue(host.RenderTransform.IsIdentity, "Fade does not move the content.");

            tabs.TransitionEffect = TabTransitionEffect.Slide;
            tabs.SelectedIndex = 2;
            Assert.IsTrue(host.RenderTransform.OffsetX > 0, "Moving to a later tab, the content enters from the right.");
            tabs.SelectedIndex = 0;
            Assert.IsTrue(host.RenderTransform.OffsetX < 0, "Moving back, it enters from the left.");

            tabs.TransitionDuration = TimeSpan.Zero;
            tabs.SelectedIndex = 1;
            Assert.AreNotEqual(ValueSource.Animation, host.GetValueSource(DrawingElement.OpacityProperty), "Zero duration switches instantly.");
        }
    }
}
