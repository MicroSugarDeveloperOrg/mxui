using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.RenderSample.ViewModels;
using MicroSugar.Mxui.RenderSample.Views.Pages;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class TitleBarVisibilityTests
{
    [TestMethod]
    public void VisibilityDefaultsAndHiddenGeometryPreserveConfiguredOptions()
    {
        TestAppContext.EnsureInitialized();
        var window = new Window { RequestedTitleBarHeight = 72, TitleBarLayoutMode = WindowTitleBarLayoutMode.Separate };
        Assert.AreEqual(WindowTitleBarVisibility.Default, window.TitleBarVisibility);
        Assert.IsFalse(WindowTitleBarPolicy.NeedsClientTitleBar(window));
        window.TitleBarVisibility = WindowTitleBarVisibility.Visible;
        Assert.IsTrue(WindowTitleBarPolicy.NeedsClientTitleBar(window));
        Assert.AreEqual(72d, WindowTitleBarPolicy.Height(window, 44));
        Assert.AreEqual(72d, WindowTitleBarPolicy.ContentInset(window, 72));
        window.TitleBarVisibility = WindowTitleBarVisibility.Hidden;
        Assert.AreEqual(0d, WindowTitleBarPolicy.Height(window, 44));
        Assert.AreEqual(0d, WindowTitleBarPolicy.ContentInset(window, 72));
        Assert.AreEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.NativeVisible(window));
        Assert.AreEqual(WindowCaptionButtons.None, WindowTitleBarPolicy.Enabled(window));
        Assert.AreEqual(72d, window.RequestedTitleBarHeight);
        window.TitleBarVisibility = WindowTitleBarVisibility.Visible;
        Assert.AreEqual(72d, WindowTitleBarPolicy.Height(window, 44));
        window.IsFullScreen = true;
        Assert.AreEqual(0d, WindowTitleBarPolicy.Height(window, 44));
        window.IsFullScreen = false;
        window.TitleBarLayoutMode = WindowTitleBarLayoutMode.Overlay;
        Assert.AreEqual(72d, WindowTitleBarPolicy.Height(window, 44));
        Assert.AreEqual(0d, WindowTitleBarPolicy.ContentInset(window, 72));
    }

    [TestMethod, DoNotParallelize]
    [DataRow(AdaptivePlatform.Android)]
    [DataRow(AdaptivePlatform.IOS)]
    [DataRow(AdaptivePlatform.Browser)]
    public void GallerySwitchFollowsThePublishedTitleBarLayout(AdaptivePlatform platform)
    {
        var app = TestAppContext.EnsureInitialized();
        var previous = app.Windows.Active;
        using var window = new Window();
        Adaptive.SetPlatform(window, platform);
        window.Show();
        window.OnActivated(EventArgs.Empty);
        try
        {
            using var page = new RenderSampleTitleBars();
            var toggle = page.Children.OfType<DrawingStack>().Single().Children.OfType<DrawingStack>()
                .SelectMany(stack => stack.Children.OfType<DrawingSwitch>())
                .Single(control => control.AutomationName == "显示主窗口标题栏");
            var model = (TitleBarLauncherModel)page.DataContext!;
            var visible = new WindowTitleBarLayout(44, new Rect(0, 0, 400, 44), Rect.Zero);

            Assert.AreEqual(false, toggle.IsChecked);
            toggle.IsChecked = true;
            Assert.AreEqual(WindowTitleBarVisibility.Visible, window.TitleBarVisibility);
            window.TitleBarLayout = visible;
            Assert.AreEqual(true, toggle.IsChecked);

            model.RestoreMainCommand.Execute(null);
            Assert.AreEqual(WindowTitleBarVisibility.Default, window.TitleBarVisibility);
            window.TitleBarLayout = default;
            Assert.AreEqual(false, toggle.IsChecked);

            window.TitleBarLayout = visible;
            Assert.AreEqual(true, toggle.IsChecked);
            window.TitleBarLayout = default;
            Assert.AreEqual(false, toggle.IsChecked);
        }
        finally
        {
            window.OnClosed(EventArgs.Empty);
            if (previous is not null) app.Windows.SetActive(previous);
        }
    }

    [TestMethod]
    public void RestoredTitleBarPageUsesItsWindowWhenTheSceneAttaches()
    {
        TestAppContext.EnsureInitialized();
        using var window = new Window { WindowStyle = WindowStyle.Single };
        Adaptive.SetPlatform(window, AdaptivePlatform.Windows);
        using var page = new RenderSampleTitleBars();
        using var scene = new DrawingScene { Content = page };
        scene.OnLoaded();
        scene.Window = window;

        var model = (TitleBarLauncherModel)page.DataContext!;
        Assert.IsTrue(model.CanConfigureMain);
        Assert.IsTrue(model.MainTitleVisible);
        model.MainTitleVisible = false;
        Assert.AreEqual(WindowTitleBarVisibility.Hidden, window.TitleBarVisibility);
        model.RestoreMainCommand.Execute(null);
        Assert.AreEqual(WindowTitleBarVisibility.Default, window.TitleBarVisibility);
        Assert.IsTrue(model.MainTitleVisible);
    }

    [TestMethod]
    public void InvalidVisibilityIsRejectedWithoutReplacingCurrentValue()
    {
        TestAppContext.EnsureInitialized();
        var window = new Window { TitleBarVisibility = WindowTitleBarVisibility.Hidden };
        window.TitleBarVisibility = (WindowTitleBarVisibility)999; // Bindable validators reject invalid values without changing effective state.
        Assert.AreEqual(WindowTitleBarVisibility.Hidden, window.TitleBarVisibility);
    }
}
