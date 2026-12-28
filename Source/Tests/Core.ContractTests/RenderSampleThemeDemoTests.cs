using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering.Hosting;
using MicroSugar.Mxui.RenderSample;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public sealed class RenderSampleThemeDemoTests
{
    private sealed class Preferences : ISystemThemeProvider
    {
        internal SystemTheme Current = SystemTheme.Light;
        internal int Watchers;
        public bool IsSupported => true;
        public event EventHandler<ThemeChangedEventArgs>? Changed;
        public SystemTheme? GetCurrentTheme() => Current;
        public void StartWatching() => Watchers++;
        public void StopWatching() => Watchers--;
        internal void Change(SystemTheme theme) { Current = theme; Changed?.Invoke(this, new(theme)); }
    }

    [TestMethod]
    public void GalleryThemeCyclesGloballyAndLiveSystemChangesSelectAntSnapshotsWithoutLosingOverrides()
    {
        var previous = MxuiApplication.SharedApplication;
        MxuiApplication.SharedApplication = null!;
        var application = TestAppContext.EnsureInitialized();
        var preferences = new Preferences(); application.AttachSystemThemeProvider(preferences);
        var theme = new AntDesignTheme(); application.Styles.Add(theme);
        try
        {
            using var first = new RenderSampleGalleryWindow();
            using var second = new RenderSampleGalleryWindow();
            var scene = (DrawingScene)((DrawingContentView)first.ExampleScroll.Children[0]).Content!;
            scene.Arrange(new Rect(0, 0, 700, 650)); scene.OnLoaded();
            var light = scene.Background;
            Assert.IsNotNull(light);
            Assert.AreEqual(ThemeVariant.Default, application.RequestedThemeVariant);
            Assert.AreEqual("切换明暗主题", first.GalleryThemeMode.Content);
            first.GalleryThemeMode.OnClick();
            Assert.AreEqual(ThemeVariant.Dark, application.RequestedThemeVariant);
            var dark = scene.Background;
            preferences.Change(SystemTheme.Dark);
            Assert.AreEqual(dark, scene.Background, "A manual override must win over an OS theme change.");
            first.GalleryThemeMode.OnClick();
            Assert.AreEqual(ThemeVariant.Light, application.RequestedThemeVariant);
            Assert.AreEqual(light, scene.Background);
            Assert.AreNotEqual(light, dark, "The live scene must select the Ant Design dark snapshot.");
            theme.Overrides["antd.primary"] = Brushes.Red;
            theme.Seed = theme.Seed.WithPrimary(Color.FromHtml("#722ed1"));
            Assert.IsTrue(scene.TryFindResource("antd.primary", out var primary));
            Assert.AreEqual(Brushes.Red, primary, "Theme switching and seed updates preserve user overrides.");
            second.GalleryThemeMode.OnClick();
            Assert.AreEqual(ThemeVariant.Dark, application.RequestedThemeVariant);
            application.RequestedThemeVariant = ThemeVariant.Default;
            Assert.AreEqual(dark, scene.Background);
            preferences.Change(SystemTheme.Light);
            Assert.AreEqual(light, scene.Background);
            first.Dispose(); second.Dispose();
            application.AttachSystemThemeProvider(null);
            Assert.AreEqual(0, preferences.Watchers, "Closing galleries releases their OS preference subscriptions.");
        }
        finally
        {
            application.AttachSystemThemeProvider(null);
            MxuiApplication.SharedApplication = previous;
        }
    }
}
