using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;

namespace MicroSugar.Mxui.ContractTests;
[TestClass]
public sealed class DrawingDefaultThemeAppearancePriorityTests
{
    [TestMethod]
    public void NormalButtonMetricsDoNotOverrideADerivedControlThemeAndVariantWithdrawalRestoresIt()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton
        {
            Content = "Theme"
        };
        scene.Content = button;
        Assert.IsTrue(button.TryFindResource(typeof(DrawingButton), out var baseline));
        button.Theme = new DrawingControlTheme(typeof(DrawingButton), new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.Scope, [new DrawingStyleSetter(DrawingElement.HeightProperty, 59d), new DrawingStyleSetter(DrawingElement.FontSizeProperty, 21d), new DrawingStyleSetter(DrawingTemplatedControl.PaddingProperty, new Thickness(22, 3)), new DrawingStyleSetter(DrawingElement.CornerRadiusProperty, new CornerRadius(12)), new DrawingStyleSetter(DrawingElement.HorizontalAlignmentProperty, HorizontalAlignment.Right)])]), basedOn: (DrawingControlTheme)baseline!);
        scene.Measure(800, 600);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();
        void AssertAppearance()
        {
            Assert.AreEqual(59d, button.Height);
            Assert.AreEqual(21d, button.FontSize);
            Assert.AreEqual(new Thickness(22, 3), button.Padding);
            Assert.AreEqual(new CornerRadius(12), button.CornerRadius);
            Assert.AreEqual(HorizontalAlignment.Right, button.HorizontalAlignment);
        }

        AssertAppearance();
        ButtonAssist.SetSize(button, ButtonSize.Small);
        Assert.AreEqual(59d, button.Height);
        Assert.AreEqual(0d, button.MinHeight);
        ButtonAssist.SetSize(button, ButtonSize.Medium);
        AssertAppearance();
        ButtonAssist.SetShape(button, ButtonShape.Circle);
        Assert.AreEqual(0d, button.Padding.Left);
        ButtonAssist.SetShape(button, ButtonShape.Default);
        AssertAppearance();
        ButtonAssist.SetIsBlock(button, true);
        Assert.AreEqual(HorizontalAlignment.Stretch, button.HorizontalAlignment);
        ButtonAssist.SetIsBlock(button, false);
        AssertAppearance();
    }

    [TestMethod]
    public void DefaultNormalButtonPaddingFollowsThemeTokensWithoutAHiddenMetricOverride()
    {
        using var scene = new DrawingScene();
        using var styles = AntDesignStyles.Attach(scene);
        using var button = new DrawingButton
        {
            Content = "Tokens"
        };
        scene.Content = button;
        scene.Measure(800, 600);
        scene.Arrange(new Rect(0, 0, 800, 600));
        scene.OnLoaded();
        scene.Resources["antd.control-padding"] = new Thickness(19, 2);
        Assert.AreEqual(new Thickness(19, 2), button.Padding);
        ButtonAssist.SetSize(button, ButtonSize.Small);
        Assert.AreEqual(19d * 7 / 15, button.Padding.Left, .00001);
        ButtonAssist.SetSize(button, ButtonSize.Medium);
        Assert.AreEqual(new Thickness(19, 2), button.Padding);
    }
}
