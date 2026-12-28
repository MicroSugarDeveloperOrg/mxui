using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingApplicationScopeContractTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    private sealed class SystemAppearance : ISystemThemeProvider
    {
        private SystemTheme _current = SystemTheme.Light;
        public bool IsSupported => true;
        public int Watching { get; private set; }
        public event EventHandler<ThemeChangedEventArgs>? Changed;
        public SystemTheme? GetCurrentTheme() => _current;
        public void StartWatching() => Watching++;
        public void StopWatching() => Watching--;
        public void Change(SystemTheme theme)
        { _current = theme; Changed?.Invoke(this, new ThemeChangedEventArgs(theme)); }
    }
    private static DrawingStyleSheet Background(Brush brush) => new([
        new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingButton>(), [
            new DrawingStyleSetter(DrawingElement.BackgroundProperty, brush)])]);

    [TestMethod]
    public void ApplicationThemeStylesAndResourcesReachMultipleIndependentScenes()
    {
        var app = new App();
        app.Styles.Add(new AntDesignTheme());
        using var first = new DrawingScene(app);
        using var second = new DrawingScene(app);
        using var a = new DrawingButton();
        using var b = new DrawingButton();
        a.StyleClasses.Add("primary"); b.StyleClasses.Add("primary");
        first.Children.Add(a); second.Children.Add(b);
        Assert.IsNotNull(a.TemplateRoot); Assert.IsNotNull(b.TemplateRoot);
        Assert.IsNull(first.LogicalParent); Assert.IsNull(second.LogicalParent);
        app.Resources["antd.primary"] = Brushes.Red;
        Assert.AreEqual(Brushes.Red, a.Background); Assert.AreEqual(Brushes.Red, b.Background);
        first.Resources["antd.primary"] = Brushes.Blue;
        Assert.AreEqual(Brushes.Blue, a.Background); Assert.AreEqual(Brushes.Red, b.Background);
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(ThemeVariant.Dark, first.ActualThemeVariant);
        a.RequestedThemeVariant = ThemeVariant.Light;
        Assert.AreEqual(ThemeVariant.Light, a.ActualThemeVariant);
        a.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Dark, a.ActualThemeVariant);
        app.Styles.Clear();
        Assert.IsNull(a.TemplateRoot); Assert.IsNull(b.TemplateRoot);
    }

    [TestMethod]
    public void LocalStylesKeepPrecedenceWhenApplicationStylesChangeAndDisposedSceneUnsubscribes()
    {
        var app = new App();
        app.Styles.Add(Background(Brushes.Red));
        using var scene = new DrawingScene(app);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        using var local = Background(Brushes.Blue).AttachScope(scene);
        app.Styles.Add(Background(Brushes.Green));
        Assert.AreEqual(Brushes.Blue, button.Background);
        local.Dispose();
        Assert.AreEqual(Brushes.Green, button.Background);
        app.Styles.RemoveAt(1);
        Assert.AreEqual(Brushes.Red, button.Background);
        scene.Dispose();
        app.Styles.Clear();
        app.RequestedThemeVariant = ThemeVariant.Dark;
        app.Resources["any"] = Brushes.White;
    }

    [TestMethod]
    public void DynamicResourcesFollowApplicationVariantsAndUpdatesWithoutLosingEditorText()
    {
        var app = new App();
        app.Resources.ThemeDictionaries.Add("light", new DrawingResourceDictionary { ["ink"] = Brushes.Black });
        app.Resources.ThemeDictionaries.Add(ThemeVariant.Dark, new DrawingResourceDictionary { ["ink"] = Brushes.White });
        using var scene = new DrawingScene(app);
        using var editor = new DrawingTextBox { Text = "保持中文" };
        scene.Children.Add(editor);
        editor.SetDynamicResource(DrawingTextBox.ForegroundProperty, "ink");
        Assert.AreEqual(Brushes.Black, editor.Foreground);
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(Brushes.White, editor.Foreground);
        app.Resources.ThemeDictionaries["dark"]["ink"] = Brushes.Red;
        Assert.AreEqual(Brushes.Red, editor.Foreground);
        Assert.AreEqual("保持中文", editor.Text);
    }

    [TestMethod]
    public void GeneratedSampleApplicationInstallsAppearanceWithoutSceneLocalAttach()
    {
        var app = new RenderSampleApp();
        using var scene = new DrawingScene(app);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        Assert.IsNotNull(button.TemplateRoot);
        Assert.IsTrue(scene.TryFindResource("sample.application-accent", out _));
        button.StyleClasses.Add("app-accent");
        app.Resources["sample.application-accent"] = Brushes.Red;
        Assert.AreEqual(Brushes.Red, button.Background);
    }

    [TestMethod]
    public void SystemThemeUpdatesScenesAndManualPreferenceOverridesItUntilDefaultIsRestored()
    {
        var app = new App();
        var system = new SystemAppearance();
        app.AttachSystemThemeProvider(system);
        // 无原生消息循环的夹具显式模拟平台初始化完成，再验场景主题订阅。
        app.ActivatePlatformServices();
        using var scene = new DrawingScene(app);
        using var other = new DrawingScene(app);
        Assert.AreEqual(1, system.Watching);
        system.Change(SystemTheme.Dark);
        Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        app.RequestedThemeVariant = ThemeVariant.Light;
        system.Change(SystemTheme.Dark);
        Assert.AreEqual(ThemeVariant.Light, scene.ActualThemeVariant);
        app.RequestedThemeVariant = ThemeVariant.Default;
        Assert.AreEqual(ThemeVariant.Dark, scene.ActualThemeVariant);
        scene.Dispose(); other.Dispose();
        Assert.AreEqual(0, system.Watching);
    }

    [TestMethod]
    public void AddingAnApplicationStylePreservesExistingTemplateAndExplicitScopeWorksBeforeBuild()
    {
        var app = new App();
        app.Styles.Add(new AntDesignTheme());
        using var scene = new DrawingScene(app);
        using var button = new DrawingButton();
        scene.Children.Add(button);
        var template = button.TemplateRoot;
        app.Styles.Add(Background(Brushes.Red));
        Assert.AreSame(template, button.TemplateRoot);
        Assert.IsTrue(app.TryFindResource(typeof(DrawingButton), out _));
    }
}
