using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Media;

namespace MicroSugar.Mxui.ContractTests;

[TestClass]
public sealed class DrawingColorPickerContractTests
{
    [TestMethod]
    [DataRow(AdaptivePlatform.Android, 48d)]
    [DataRow(AdaptivePlatform.IOS, 44d)]
    [DataRow(AdaptivePlatform.MacOS, 0d)]
    [DataRow(AdaptivePlatform.Windows, 0d)]
    [DataRow(AdaptivePlatform.Linux, 0d)]
    [DataRow(AdaptivePlatform.Browser, 0d)]
    public void TriggerCentersSwatchAndLabelInsideChrome(AdaptivePlatform platform, double touchHeight)
    {
        using var scene = new DrawingScene(null);
        using var theme = AntDesignStyles.Attach(scene);
        Adaptive.SetPlatform(scene, platform);
        Adaptive.SetInteraction(scene, touchHeight > 0 ? AdaptiveInteraction.Touch : AdaptiveInteraction.Pointer);
        scene.OnLoaded();

        foreach (var (size, visualHeight) in new[] { (InputSize.Small, 24d), (InputSize.Medium, 32d), (InputSize.Large, 40d) })
        {
            using var picker = new DrawingColorPicker();
            using var labelContent = new DrawingBorder { Width = 60, Height = 14 };
            PickerAssist.SetSize(picker, size);
            ColorPickerAssist.SetShowText(picker, true);
            ColorPickerAssist.SetText(picker, labelContent);
            scene.Content = picker;
            scene.Measure(600, 400);
            scene.Arrange(new Rect(0, 0, 600, 400));
            scene.UpdateLayout();

            var parts = picker.TemplateNameScope!;
            Assert.IsFalse(picker.CanDrawRoundedChromeBeforeClip, "The template part owns the background and border.");
            var chrome = DrawingVisualGeometry.GetBounds(scene, parts.Get<DrawingElement>("PART_ColorChrome"))!.Value;
            var trigger = DrawingVisualGeometry.GetBounds(scene, parts.Get<DrawingButton>("PART_DropDownButton"))!.Value;
            var swatch = DrawingVisualGeometry.GetBounds(scene, parts.Get<AntDesignColorSwatch>("PART_ColorSwatch"))!.Value;
            var label = DrawingVisualGeometry.GetBounds(scene, parts.Get<DrawingContentPresenter>("PART_Description").PresentedContent!)!.Value;
            var center = (chrome.Top + chrome.Bottom) / 2;
            Assert.AreEqual(visualHeight, chrome.Height, 0.01, $"{platform} {size} chrome height");
            var hitHeight = Math.Max(touchHeight, visualHeight);
            Assert.AreEqual(hitHeight, picker.LayoutRect.Height, 0.01, $"{platform} {size} reserved height");
            Assert.AreEqual(hitHeight, trigger.Height, 0.01, $"{platform} {size} trigger height");
            Assert.AreEqual(center, (trigger.Top + trigger.Bottom) / 2, 0.01, $"{platform} {size} trigger center");
            Assert.AreEqual(center, (swatch.Top + swatch.Bottom) / 2, 0.01, $"{platform} {size} swatch center");
            Assert.AreEqual(center, (label.Top + label.Bottom) / 2, 0.01, $"{platform} {size} label center");
            scene.Content = null;
        }
    }

    [TestMethod]
    public void CustomTemplateWithoutChromeKeepsThePickerBackground()
    {
        using var picker = new DrawingColorPicker { Template = new DrawingControlTemplate(_ => new DrawingBorder()) };
        picker.Measure(100, 40);
        Assert.IsNotNull(picker.TemplateRoot);
        Assert.IsTrue(picker.CanDrawRoundedChromeBeforeClip);
    }

    [TestMethod]
    public void PaletteIsAnIndependentImmutableSnapshot()
    {
        var entries = new[] { new ColorPaletteEntry("Red", Colors.Red) }; var palette = new ColorPalette(entries);
        entries[0] = new("Blue", Colors.Blue);
        Assert.AreEqual(Colors.Red, palette[0].Color);
        Assert.ThrowsExactly<ArgumentException>(() => new ColorPalette(new ColorPaletteEntry[] { null! }));
    }
    [TestMethod]
    public void ThemeContainsPaletteWithoutExtraApplicationIncludes()
    {
        var theme = new AntDesignTheme();
        Assert.IsTrue(theme.Resources.TryFindResource("antd.primary", "light", out var light));
        Assert.IsTrue(theme.Resources.TryFindResource("antd.primary", "dark", out var dark)); Assert.AreNotEqual(light, dark);
        var first = AntDesignPalette.CreateResources(); var second = AntDesignPalette.CreateResources();
        first["custom"] = Brushes.Red; Assert.IsFalse(second.TryFindResource("custom", out _));
        Assert.IsFalse(theme.Resources.TryFindResource("library.accent", out _));
        var swatches = AntDesignPalette.CreatePresetPalette();
        Assert.AreEqual(((SolidColorBrush)light!).Color, swatches[0].Color);
        Assert.AreNotEqual(swatches[0].Color, AntDesignPalette.CreatePresetPalette("dark")[0].Color);
        Assert.ThrowsExactly<ArgumentException>(() => AntDesignPalette.CreatePresetPalette("unknown"));
    }
    [TestMethod]
    public void HexCommitRetainsPreviousColorOnInvalidInputAndRespectsReadonly()
    {
        using var picker = new DrawingColorPicker { SelectedColor = Colors.Red };
        picker.Text = "#8000FF00"; Assert.IsTrue(picker.CommitText()); Assert.AreEqual(Color.FromArgb(128, 0, 255, 0), picker.SelectedColor);
        picker.Text = "bad value"; Assert.IsFalse(picker.CommitText()); Assert.IsTrue(picker.HasInvalidText);
        Assert.AreEqual(Color.FromArgb(128, 0, 255, 0), picker.SelectedColor);
        picker.IsReadOnly = true; picker.Text = "#0000FF"; Assert.IsFalse(picker.CommitText()); Assert.IsFalse(picker.SetHsv(240, 1, 1));
    }
    [TestMethod]
    public void HsvAndPresetsShareTheBindableColorState()
    {
        using var picker = new DrawingColorPicker { Palette = new(new[] { new ColorPaletteEntry("Blue", Colors.Blue) }) };
        var changes = 0; picker.ColorChanged += (_, _) => changes++;
        Assert.IsTrue(picker.SetHsv(120, 1, 1, .5)); Assert.AreEqual(Color.FromArgb(128, 0, 255, 0), picker.SelectedColor);
        Assert.IsTrue(picker.SelectPaletteColor(0)); Assert.AreEqual(Colors.Blue, picker.SelectedColor); Assert.AreEqual(2, changes);
        Assert.IsFalse(picker.SelectPaletteColor(1)); picker.IsEnabled = false; Assert.IsFalse(picker.SelectPaletteColor(0));
    }
    [TestMethod]
    public void TemplatePartsKeepHueAndSaturationWhenBrightnessReachesBlack()
    {
        using var scene = new DrawingScene(null); using var style = AntDesignStyles.Attach(scene);
        var picker = new DrawingColorView(); scene.Children.Add(picker); picker.Measure(300, 700); picker.Arrange(new Rect(0, 0, 300, 700));
        Assert.IsTrue(picker.SetHsv(240, .8, 0));
        var scope = picker.TemplateNameScope!;
        Assert.AreEqual(240, scope.Get<DrawingSlider>("PART_Hue").Value);
        Assert.AreEqual(.8, scope.Get<DrawingSlider>("PART_Saturation").Value);
        scope.Get<DrawingSlider>("PART_Value").Value = 1;
        Assert.IsTrue(picker.SelectedColor.B > picker.SelectedColor.R);
        var oldEditor = scope.Get<DrawingTextBox>("PART_TextBox"); picker.Template = new DrawingControlTemplate(_ => new DrawingBorder());
        oldEditor.Text = "#FF0000"; Assert.AreNotEqual(Colors.Red, picker.SelectedColor, "Retired template subscriptions must not change functional state.");
    }
}
