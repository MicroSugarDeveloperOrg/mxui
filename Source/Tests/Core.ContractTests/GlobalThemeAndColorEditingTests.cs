using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class GlobalThemeAndColorEditingTests
{
    private sealed class App : MxuiApplication
    {
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
    [TestMethod]
    public void ApplicationThemeSwitchPublishesOneSceneInvalidationWithoutRebuildingTemplates()
    {
        var app = new App(); app.Styles.Add(new AntDesignTheme());
        using var scene = new DrawingScene(app);
        var buttons = Enumerable.Range(0, 20).Select(_ => new DrawingButton { Content = "Theme" }).ToArray();
        foreach (var button in buttons) scene.Children.Add(button);
        var templates = buttons.Select(button => button.TemplateRoot).ToArray();
        var invalidations = 0; scene.Invalidated += (_, _) => invalidations++;
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual(1, invalidations, "Publish the complete theme change as one scene repaint, not one request per setter/control.");
        for (var i = 0; i < buttons.Length; i++) Assert.AreSame(templates[i], buttons[i].TemplateRoot);
    }

    [TestMethod]
    public void GalleryPrimaryColorUpdatesExistingAndFutureScenesAndKeepsUserOverrides()
    {
        var app = new App(); var theme = new AntDesignTheme(); app.Styles.Add(theme);
        using var first = new DrawingScene(app);
        var global = new DrawingButton(); global.StyleClasses.Add("primary"); first.Children.Add(global);
        var local = new DrawingButton { Background = Brushes.Green }; local.StyleClasses.Add("primary"); first.Children.Add(local);
        var root = global.TemplateRoot;
        using (var page = new RenderSampleAlgorithmThemes(app))
        {
            Assert.AreSame(theme, page.AntTheme); Assert.AreEqual(0, page.AntPreview.Styles.Count);
            page.SetPrimary(Color.FromHtml("#722ed1"));
            Assert.AreEqual(Color.FromHtml("#722ed1"), ((SolidColorBrush)global.Background!).Color);
            Assert.AreEqual(Brushes.Green, local.Background); Assert.AreSame(root, global.TemplateRoot);
        }
        using var second = new DrawingScene(app);
        var later = new DrawingButton(); later.StyleClasses.Add("primary"); second.Children.Add(later);
        Assert.AreEqual(global.Background, later.Background);
        app.RequestedThemeVariant = ThemeVariant.Dark;
        Assert.AreEqual("dark", first.ThemeVariant); Assert.AreEqual("dark", second.ThemeVariant);
        using var reopened = new RenderSampleAlgorithmThemes(app);
        Assert.AreSame(theme, reopened.AntTheme);
        reopened.ToggleOverride(); reopened.SetPrimary(Colors.Blue);
        Assert.AreEqual(Brushes.Red, global.Background); Assert.AreEqual(Brushes.Red, later.Background);
    }
    [TestMethod]
    public void RgbSpectrumAndHsvSynchronizeWithoutLosingBlackCoordinates()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var view = new DrawingColorView(); scene.Children.Add(view);
        var scope = view.TemplateNameScope!;
        var spectrum = scope.Get<DrawingColorSpectrum>("PART_Spectrum");
        view.SetHsv(240, .8, 0, .5);
        Assert.AreEqual(240, spectrum.Hue); Assert.AreEqual(.8, spectrum.Saturation);
        var brightnessRamp = (LinearGradientBrush)scope.Get<DrawingColorSlider>("PART_Value").RampBrush!;
        Assert.IsTrue(brightnessRamp.GradientStops[1].Color.B > brightnessRamp.GradientStops[1].Color.R);
        spectrum.SetPosition(.8, 1);
        Assert.IsTrue(view.SelectedColor.B > view.SelectedColor.R); Assert.AreEqual(128, view.SelectedColor.A);
        scope.Get<DrawingNumericUpDown>("PART_Red").Value = 255;
        Assert.AreEqual(255, view.SelectedColor.R);
        var before = view.SelectedColor; view.IsReadOnly = true;
        Assert.IsFalse(spectrum.SetPosition(1, 1)); Assert.AreEqual(before, view.SelectedColor);
        view.IsReadOnly = false; view.IsEnabled = false;
        Assert.IsFalse(spectrum.SetPosition(0, 0));
    }
    [TestMethod]
    public void ReplacementViewTemplateHasNoRequiredPartsAndDetachedPartsCannotEdit()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var view = new DrawingColorView(); scene.Children.Add(view);
        var old = view.TemplateNameScope!.Get<DrawingColorSpectrum>("PART_Spectrum");
        var retiredRgb = view.TemplateNameScope.Get<DrawingNumericUpDown>("PART_Red");
        // A third-party theme owns the entire tree; the common behavior still works without any standard parts.
        view.Theme = new DrawingControlTheme(typeof(DrawingColorView), template: new DrawingControlTemplate(_ => new DrawingPanel()));
        view.SetHsv(120, 1, 1);
        old.SetHsv(0, 1, 1); retiredRgb.Value = 255;
        Assert.AreEqual(Colors.Lime, view.SelectedColor);
        view.Text = "#FF0000"; Assert.IsTrue(view.CommitText()); Assert.AreEqual(Colors.Red, view.SelectedColor);
        view.Background = Brushes.Blue;
        Assert.AreEqual(Brushes.Blue, view.Background);
    }
    [TestMethod]
    public void DropdownUsesEditorAndTemplateReplacementClosesItsPopup()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var picker = new DrawingColorPicker { SelectedColor = Colors.Red }; scene.Children.Add(picker);
        scene.Measure(800, 800); scene.Arrange(new Rect(0, 0, 800, 800));
        picker.IsDropDownOpen = true;
        picker.Editor.SetHsv(240, 1, 1);
        Assert.AreEqual(Colors.Blue, picker.SelectedColor);
        picker.Template = new DrawingControlTemplate(_ => new DrawingBorder());
        Assert.IsFalse(picker.IsDropDownOpen);
        Assert.IsTrue(picker.SetHsv(120, 1, 1)); Assert.AreEqual(Colors.Lime, picker.SelectedColor);
        picker.IsReadOnly = true; Assert.IsFalse(picker.SelectPaletteColor(0));
    }
    [TestMethod]
    public void ColorSlidersExposeComponentColorsAndReverseGradientWithTheirInputAxis()
    {
        using var slider = new DrawingColorSlider { Component = ColorComponent.Red, SelectedColor = Colors.Black };
        slider.Value = 255; Assert.AreEqual(Colors.Red, slider.SelectedColor);
        slider.Component = ColorComponent.Alpha; slider.Value = .5;
        Assert.AreEqual(128, slider.SelectedColor.A);
        slider.Orientation = Orientation.Vertical;
        var ramp = (LinearGradientBrush)slider.RampBrush!;
        Assert.AreEqual(new Point(0, 1), ramp.StartPoint); Assert.AreEqual(new Point(0, 0), ramp.EndPoint);
        slider.IsDirectionReversed = true;
        Assert.AreEqual(new Point(0, 0), ((LinearGradientBrush)slider.RampBrush!).StartPoint);
    }
    [TestMethod]
    public void SpectrumKeyboardRetainsAlphaAndStopsWhenReadonly()
    {
        using var scene = new DrawingScene(null); using var theme = AntDesignStyles.Attach(scene);
        var spectrum = new DrawingColorSpectrum(); scene.Children.Add(spectrum);
        scene.OnGotFocus(EventArgs.Empty);
        spectrum.SetHsv(120, .5, .5, .25); Assert.IsTrue(spectrum.Focus());
        spectrum.OnKeyDown(new KeyEventArgs(Key.Right));
        Assert.AreEqual(.51, spectrum.Saturation, 1e-8); Assert.AreEqual(.25, spectrum.Alpha, 1e-8);
        spectrum.IsReadOnly = true; spectrum.OnKeyDown(new KeyEventArgs(Key.Up));
        Assert.AreEqual(.5, spectrum.Value, 1e-8);
    }
    [TestMethod]
    public void SpectrumAndReplaceablePreviewPaintColorsAndTransparency()
    {
        using var spectrumScene = new DrawingScene(null);
        using var style = AntDesignStyles.Attach(spectrumScene);
        var spectrum = new DrawingColorSpectrum { Width = 128, Height = 128 };
        spectrum.SetHsv(0, .5, .5); spectrumScene.Children.Add(spectrum);
        var image = spectrumScene.RenderToImage(TestSnapshots.Create(), new(new Size(128, 128)));
        var pixels = image.CopyRgba32Pixels();
        var red = (16 * 128 + 112) * 4; var white = (8 * 128 + 8) * 4; var black = (120 * 128 + 64) * 4;
        Assert.IsTrue(pixels[red] > 180 && pixels[red + 1] < 70 && pixels[red + 2] < 70);
        Assert.IsTrue(pixels[white] > 200 && pixels[white + 1] > 200 && pixels[white + 2] > 200);
        Assert.IsTrue(pixels[black] < 40 && pixels[black + 1] < 40 && pixels[black + 2] < 40);

        using var previewScene = new DrawingScene(null);
        var preview = new DrawingColorPreviewer
        {
            Width = 24, Height = 12, TileSize = 6,
            CheckerLight = Brushes.White, CheckerDark = Brushes.Black,
            Color = Color.FromArgb(128, 255, 0, 0),
            Template = new DrawingControlTemplate(_ => new DrawingColorPreviewPresenter()),
        };
        previewScene.Children.Add(preview);
        var alpha = previewScene.RenderToImage(TestSnapshots.Create(), new(new Size(24, 12))).CopyRgba32Pixels();
        var light = (3 * 24 + 3) * 4; var dark = (3 * 24 + 9) * 4;
        Assert.AreEqual(255, alpha[light]); Assert.AreEqual(255, alpha[light + 3]);
        Assert.IsTrue(alpha[light + 1] is >= 126 and <= 128);
        Assert.IsTrue(alpha[dark] is >= 127 and <= 129);
        Assert.AreEqual(0, alpha[dark + 1]); Assert.AreEqual(255, alpha[dark + 3]);
    }
}
