using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public class DrawingThemeSessionContractTests
{
    private sealed class ThemeInk : DrawingElement
    {
        protected override void OnDraw(MicroSugar.Mxui.Rendering.IDrawingContext context)
            => context.FillRectangle(new Rect(0, 0, 20, 20), ActualThemeVariant.Equals(MicroSugar.Mxui.ThemeVariant.Dark) ? Colors.White : Colors.Black);
    }
    [TestMethod]
    public void ThemeChangesScheduleCustomInkWithoutStyleOrResourceSetters()
    {
        using var scene = new DrawingScene(null); using var ink = new ThemeInk();
        scene.Children.Add(ink);
        using var session = new DrawingThemeSession(scene, preference: DrawingThemePreference.Light);
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        session.Preference = DrawingThemePreference.Dark;
        Assert.AreEqual(ThemeVariant.Dark, ink.ActualThemeVariant);
        Assert.IsTrue(invalidations > 0, "Inherited theme changes must repaint theme-dependent custom ink without waiting for pointer input.");
    }

    [TestMethod]
    public void SystemChangeAndLocalOverrideRemainIndependent()
    {
        using var scene = new DrawingScene(null);
        using var panel = new DrawingPanel();
        using var box = new DrawingTextBox();
        scene.Children.Add(panel);
        panel.Children.Add(box);
        var system = new FakeTheme { Current = SystemTheme.Light };
        using var session = new DrawingThemeSession(scene, system);

        Assert.AreEqual(DrawingThemeVariants.Light, box.ThemeVariant);
        panel.ThemeVariant = DrawingThemeVariants.Dark;
        Assert.AreEqual(DrawingThemeVariants.Dark, box.ThemeVariant);
        system.Emit(SystemTheme.Dark);
        system.Emit(SystemTheme.Light);
        Assert.AreEqual(DrawingThemeVariants.Dark, box.ThemeVariant);
        panel.ClearValue(DrawingElement.ThemeVariantProperty);
        Assert.AreEqual(DrawingThemeVariants.Light, box.ThemeVariant);

        session.Preference = DrawingThemePreference.Dark;
        Assert.AreEqual(DrawingThemeVariants.Dark, box.ThemeVariant);
        system.Emit(SystemTheme.Light);
        Assert.AreEqual(DrawingThemeVariants.Dark, box.ThemeVariant);
        session.Dispose();
        Assert.IsNull(box.ThemeVariant);
    }

    [TestMethod]
    public void RootLocalThemeOverridesButDoesNotDestroySessionContribution()
    {
        using var root = new DrawingPanel();
        using var session = new DrawingThemeSession(root, preference: DrawingThemePreference.Dark);
        root.ThemeVariant = "custom";
        Assert.AreEqual("custom", root.ThemeVariant);
        root.ClearValue(DrawingElement.ThemeVariantProperty);
        Assert.AreEqual(DrawingThemeVariants.Dark, root.ThemeVariant);
    }

    [TestMethod]
    public void ThemeVariantReevaluatesStyleResourcesWithoutRecreatingEditor()
    {
        using var scene = new DrawingScene();
        using var island = new DrawingPanel();
        using var box = new DrawingTextBox { Text = "keep me" };
        scene.Children.Add(island);
        island.Children.Add(box);
        scene.Resources["body-font"] = FontFamily.System;
        scene.Resources.ThemeDictionaries[DrawingThemeVariants.Light] = new DrawingResourceDictionary
        { ["text-foreground"] = Brushes.Black };
        scene.Resources.ThemeDictionaries[DrawingThemeVariants.Dark] = new DrawingResourceDictionary
        { ["text-foreground"] = Brushes.White };
        var sheet = new DrawingStyleSheet([new DrawingStyleRule(DrawingStyleSelector.ForType<DrawingTextBox>(),
        [
            new DrawingStyleSetter(DrawingTextBox.ForegroundProperty,
                new DrawingStyleResourceReference("text-foreground")),
            new DrawingStyleSetter(DrawingElement.FontFamilyProperty,
                new DrawingStyleResourceReference("body-font"))
        ])]);
        using var styles = sheet.AttachScope(scene);
        using var theme = new DrawingThemeSession(scene, preference: DrawingThemePreference.Light);
        Assert.AreEqual(Brushes.Black, box.Foreground);
        Assert.AreEqual("keep me", box.Text);

        island.ThemeVariant = DrawingThemeVariants.Dark;
        Assert.AreEqual(Brushes.White, box.Foreground);
        theme.Preference = DrawingThemePreference.Dark;
        island.ClearValue(DrawingElement.ThemeVariantProperty);
        Assert.AreEqual(Brushes.White, box.Foreground);
        scene.Resources["body-font"] = FontFamily.Installed("Example Sans");
        Assert.AreEqual("Example Sans", box.TextStyle.FontFamily);
        Assert.AreEqual("keep me", box.Text);
    }

    private sealed class FakeTheme : ISystemThemeProvider
    {
        public SystemTheme? Current { get; set; }
        public bool IsSupported => true;
        public event EventHandler<ThemeChangedEventArgs>? Changed;
        public SystemTheme? GetCurrentTheme() => Current;
        public void StartWatching() { }
        public void StopWatching() { }
        public void Emit(SystemTheme theme)
        { Current = theme; Changed?.Invoke(this, new ThemeChangedEventArgs(theme)); }
    }
}
