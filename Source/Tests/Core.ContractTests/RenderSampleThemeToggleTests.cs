using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class RenderSampleThemeToggleTests
{
    [TestMethod]
    [DataRow(36, "局部 Light / Dark")]
    [DataRow(29, "切换局部 Light / Dark")]
    [DataRow(9, "切换本页 Light / Dark")]
    public void LocalThemeButtonCanReturnToLight(int category, string caption)
    {
        using var scene = new DrawingScene { AnimationsEnabled = false };
        using var styles = AntDesignStyles.Attach(scene);
        using var page = new RenderSampleGalleryPage(category, _ => { });
        scene.Children.Add(page);
        scene.Arrange(new Rect(0, 0, 1280, 720)); scene.OnLoaded();
        var button = DrawingTemplatedControl.EnumerateGeneratedTree(page).OfType<DrawingButton>()
            .Single(item => Equals(item.Content, caption));
        button.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        Assert.AreEqual(ThemeVariant.Dark, button.ActualThemeVariant);
        button.OnClick(new ClickEventArgs(isKeyboardOriginated: true));
        Assert.AreEqual(ThemeVariant.Light, button.ActualThemeVariant);
    }
}
