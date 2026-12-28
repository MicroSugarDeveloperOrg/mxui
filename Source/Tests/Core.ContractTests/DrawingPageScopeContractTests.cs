using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingPageScopeContractTests
{
    private static DrawingStyleSheet Background(Brush value) => new([
        new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(), [
            new DrawingStyleSetter(DrawingElement.BackgroundProperty, value)])]);

    [TestMethod]
    public void PageResourcesFollowNativeReparentingAndNeverBecomeDrawingParents()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.SetDynamicResource(DrawingElement.BackgroundProperty, "accent");
        using var host = new DrawingContentView(scene);
        using var panel = new StackPanel();
        panel.Children.Add(host);
        using var first = new UserControl();
        using var second = new UserControl();
        first.Resources["accent"] = Brushes.Red;
        second.Resources["accent"] = Brushes.Blue;
        first.Content = panel;
        Assert.AreEqual(Brushes.Red, button.Background);
        first.Content = null;
        second.Content = panel;
        Assert.AreEqual(Brushes.Blue, button.Background);
        first.Resources["accent"] = Brushes.Gold;
        Assert.AreEqual(Brushes.Blue, button.Background);
        second.Resources["accent"] = Brushes.Green;
        Assert.AreEqual(Brushes.Green, button.Background);
        Assert.IsNull(scene.LogicalParent); Assert.IsNull(scene.VisualParent);
        host.Dispose();
        Assert.IsNull(button.Background);
        second.Resources["accent"] = Brushes.Red;
        Assert.IsNull(button.Background);
    }

    [TestMethod]
    public void SceneMergedResourcesOverridePageFallbackWithoutAnApplication()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        var local = new DrawingResourceDictionary { ["accent"] = Brushes.Green };
        scene.Resources.MergedDictionaries.Add(local);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        button.SetDynamicResource(DrawingElement.BackgroundProperty, "accent");
        using var host = new DrawingContentView(scene);
        using var page = new UserControl { Content = host };
        page.Resources["accent"] = Brushes.Red;
        Assert.AreEqual(Brushes.Green, button.Background);
        local.Remove("accent");
        Assert.AreEqual(Brushes.Red, button.Background);
    }

    [TestMethod]
    public void InnerPageStylesAndThemeOverrideOuterAndRestoreAfterRemoval()
    {
        TestAppContext.EnsureInitialized();
        using var scene = new DrawingScene(null);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        using var host = new DrawingContentView(scene);
        using var inner = new UserControl { Content = host };
        using var outer = new Window { Content = inner };
        outer.Styles.Add(new AntDesignTheme());
        outer.Styles.Add(Background(Brushes.Red));
        inner.Styles.Add(Background(Brushes.Blue));
        Assert.IsNotNull(button.TemplateRoot);
        Assert.AreEqual(Brushes.Blue, button.Background);
        using var local = Background(Brushes.Green).AttachScope(scene);
        inner.Styles.Add(Background(Brushes.Gold));
        Assert.AreEqual(Brushes.Green, button.Background);
        local.Dispose(); Assert.AreEqual(Brushes.Gold, button.Background);
        inner.Styles.Clear(); Assert.AreEqual(Brushes.Red, button.Background);
        outer.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        inner.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(ThemeVariant.Light, scene.ActualThemeVariant);
        inner.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        outer.Dispose();
        Assert.IsNull(button.TemplateRoot);
        Assert.IsNull(button.Background);
    }

    [TestMethod]
    public void GeneratedPageAppliesInlineThemeBasedOnTemplateAndLiveResourceValues()
    {
        TestAppContext.EnsureInitialized();
        using var page = new RenderSampleUserControl();
        var button = (DrawingButton)page.UserControlDrawingScene.Children[0];
        Assert.IsInstanceOfType<DrawingButtonPresenter>(button.TemplateRoot);
        Assert.AreEqual(new CornerRadius(6), button.CornerRadius);
        page.Resources["sample.page-accent"] = Brushes.Red;
        Assert.AreEqual(Brushes.Red, button.BorderBrush);
        Assert.AreEqual(button.BorderBrush, ((DrawingButtonPresenter)button.TemplateRoot!).BorderBrush);
        Assert.AreEqual("Native from UserControl XAML", page.NativeMarkupButton.Content);
    }
}
