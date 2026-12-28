using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.DrawControls.Styles;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using MediaColor = MicroSugar.Mxui.Media.Color;
namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    public void SplitButtonsShareButtonMetricsJoinOnlyOuterCornersAndKeepActionsSeparate()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var stack = new DrawingStack { Spacing = 12, Margin = new Thickness(24) }; f.Scene.Content = stack;
        foreach (var size in new[] { ButtonSize.Small, ButtonSize.Medium, ButtonSize.Large })
        {
            var flyout = new DrawingMenuFlyout(); flyout.Items.Add(new DrawingMenuItem { Header = "Action" });
            var split = new DrawingSplitButton { Content = "Run", DropDownFlyout = flyout }; ButtonAssist.SetSize(split, size); stack.Children.Add(split);
            split.StyleClasses.Add("primary"); f.Paint();
            var side = size == ButtonSize.Small ? 24 : size == ButtonSize.Large ? 40 : 32;
            Assert.AreEqual((double)side, split.LayoutRect.Height);
            var primary = split.TemplateNameScope!.Get<AntDesignInteractionBorder>("PART_Container");
            var secondary = split.TemplateNameScope.Get<DrawingButton>("PART_SecondaryButton");
            Assert.AreEqual(0d, primary.CornerRadius.TopRight); Assert.AreEqual(0d, secondary.CornerRadius.TopLeft);
            Assert.AreEqual((double)side, secondary.LayoutRect.Width); Assert.IsTrue(secondary.CornerRadius.TopRight > 0);
            var glyph = SelectWalk(secondary).OfType<AntDesignSplitButtonGlyph>().Single();
            double glyphX = glyph.LayoutRect.Width / 2, glyphY = glyph.LayoutRect.Height / 2;
            for (var node = (IDrawingElement)glyph; node is not null; node = node.VisualParent) { glyphX += node.LayoutRect.X; glyphY += node.LayoutRect.Y; }
            var ink = f.Bitmap.GetPixel((int)Math.Round(glyphX * 1.25), (int)Math.Round(glyphY * 1.25));
            Assert.IsTrue(ink.R > 180 && ink.G > 180 && ink.B > 180, "The default secondary vector icon must paint in the button foreground.");
            var clicks = 0; split.Click += (_, _) => clicks++;
            f.Click(secondary); f.Paint(); Assert.AreEqual(0, clicks); Assert.IsTrue(flyout.IsOpen);
            flyout.CloseImmediately(); f.Paint();
            f.Click(primary); f.Paint(); Assert.AreEqual(1, clicks); Assert.IsFalse(flyout.IsOpen);
            f.Scene.IsReducedMotionPreferred = false; f.Scene.AnimationsEnabled = true;
            split.IsLoading = true; f.Paint(); Assert.IsFalse(secondary.IsInputEnabled); f.Click(primary); Assert.AreEqual(1, clicks);
            var loading = split.TemplateNameScope.Get<AntDesignButtonLoading>("PART_Loading"); Assert.IsTrue(loading.IsAnimating);
            f.Scene.AnimationsEnabled = false; f.Paint(); Assert.IsFalse(loading.IsAnimating);
            split.IsLoading = false; split.FlowDirection = DrawingFlowDirection.RightToLeft; f.Paint();
            Assert.AreEqual(0d, secondary.LayoutRect.X); Assert.AreEqual(0d, primary.CornerRadius.TopLeft); Assert.AreEqual(0d, secondary.CornerRadius.TopRight);
        }
    }

    [TestMethod]
    public void ColorTriggerSizesPopupFormatsAndClearUseNormalPointerAndModelUpdates()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var stack = new DrawingStack { Spacing = 12, Margin = new Thickness(24) }; f.Scene.Content = stack;
        foreach (var size in new[] { InputSize.Small, InputSize.Medium, InputSize.Large })
        {
            var picker = new DrawingColorPicker { SelectedColor = MediaColor.FromHtml("#1677FF") }; PickerAssist.SetSize(picker, size); stack.Children.Add(picker); f.Paint();
            var side = size == InputSize.Small ? 24d : size == InputSize.Large ? 40d : 32d;
            var swatch = picker.TemplateNameScope!.Get<AntDesignColorSwatch>("PART_ColorSwatch"); var description = picker.TemplateNameScope.Get<DrawingContentPresenter>("PART_Description");
            Assert.AreEqual(side, picker.LayoutRect.Height); Assert.IsTrue(picker.LayoutRect.Width <= side + 2, $"{size}: trigger width {picker.LayoutRect.Width}; swatch {swatch.DesiredSize}; description visible {description.IsVisible}");
        }
        var main = new DrawingColorPicker { SelectedColor = MediaColor.FromHtml("#1677FF"), AllowClear = true, Palette = AntDesignPalette.CreatePresetPalette() };
        ColorPickerAssist.SetShowText(main, true); stack.Children.Add(main); f.Paint();
        Assert.IsTrue(main.LayoutRect.Width > 70);
        f.Click(main.TemplateNameScope!.Get<DrawingButton>("PART_DropDownButton")); f.Paint();
        Assert.IsTrue(main.IsDropDownOpen, "The color trigger must open its popup with one physical click."); Assert.IsTrue(main.DropDownPopup.LayoutRect.Height < 450, $"Popup height {main.DropDownPopup.LayoutRect.Height}");
        var palette = main.Editor.TemplateNameScope!.Get<DrawingListBox>("PART_Palette");
        var swatches = SelectWalk(palette).OfType<DrawingColorPreviewer>().ToArray();
        Assert.AreEqual(main.Palette!.Count, swatches.Length); Assert.IsTrue(swatches.All(p => p.LayoutRect.Width >= 18 && p.LayoutRect.Height >= 18), "Preset swatches must fit inside compact list item padding.");
        var format = main.Editor.TemplateNameScope!.Get<DrawingComboBox>("PART_Format");
        f.Click(format); f.Paint(); Assert.IsTrue(format.IsDropDownOpen);
        f.Click(SelectRow(format, 1)); f.Paint(); Assert.AreEqual(DrawingColorFormat.Rgb, main.Format); Assert.IsTrue(main.IsDropDownOpen);
        var red = main.Editor.TemplateNameScope.Get<DrawingNumericUpDown>("PART_Red"); red.Value = 100;
        Assert.AreEqual((byte)100, main.SelectedColor.R);
        main.IsAlphaEnabled = false; f.Paint(); Assert.IsFalse(main.Editor.TemplateNameScope.Get<DrawingColorSlider>("PART_Alpha").IsVisible);
        f.Click(main.Editor.TemplateNameScope.Get<DrawingButton>("PART_Clear")); f.Paint(); Assert.IsTrue(main.IsCleared); Assert.IsNull(main.PreviewBrush);
        main.IsDropDownOpen = false; main.IsEnabled = false; f.Click(main); f.Paint(); Assert.IsFalse(main.IsDropDownOpen);
        var hover = new DrawingColorPicker { Trigger = DrawingColorPickerTrigger.Hover }; stack.Children.Add(hover); f.Paint();
        f.Pointer(hover, PointerPhase.Moved); f.Paint(); Assert.IsTrue(hover.IsDropDownOpen);
        hover.IsReadOnly = true; f.Paint(); Assert.IsFalse(hover.IsDropDownOpen);
    }

    [TestMethod]
    public void ColorGradientPointerAndKeyboardEditTheSameBoundStopsAndRetireTemplateParts()
    {
        using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false;
        var view = new DrawingColorView { AllowGradient = true, Mode = DrawingColorPickerMode.Gradient, Gradient = new LinearGradientBrush(Colors.Red, Colors.Blue), Margin = new Thickness(24), VerticalAlignment = VerticalAlignment.Top };
        f.Scene.Content = view; f.Paint();
        var bar = view.TemplateNameScope!.Get<DrawingColorGradientBar>("PART_Gradient");
        f.Click(bar); f.Paint(); Assert.AreEqual(3, view.Gradient.GradientStops.Count); Assert.AreEqual(1, view.SelectedStopIndex);
        var before = view.Gradient.GradientStops[1].Offset;
        bar.Focus(); f.Scene.OnKeyDown(new KeyEventArgs(Key.Right)); f.Paint();
        Assert.IsTrue(view.Gradient.GradientStops[1].Offset > before);
        f.Scene.OnKeyDown(new KeyEventArgs(Key.Delete)); f.Paint(); Assert.AreEqual(2, view.Gradient.GradientStops.Count);
        var oldGradient = view.Gradient; view.Template = new DrawingControlTemplate(_ => new DrawingPanel()); f.Paint();
        bar.AddStop(.4); Assert.AreSame(oldGradient, view.Gradient);
        view.ClearValue(DrawingTemplatedControl.TemplateProperty); f.Paint(); Assert.IsNotNull(view.TemplateNameScope!.Find<DrawingColorGradientBar>("PART_Gradient"));
    }

    public static void RenderSplitColorGallery(string output)
    {
        Directory.CreateDirectory(output);
        foreach (var theme in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            using var f = new InputRasterFixture(); f.Scene.AnimationsEnabled = false; f.Scene.RequestedThemeVariant = theme;
            var colors = new RenderSampleColorPickers { Margin = new Thickness(24) }; f.Scene.Content = new DrawingScrollViewer { Content = colors };
            f.Paint(); f.Bitmap.Save(Path.Combine(output, $"color-{theme}.png"));
            colors.GradientPicker.IsDropDownOpen = true; f.Paint(); f.Bitmap.Save(Path.Combine(output, $"gradient-popup-{theme}.png"));
            f.Scene.Content = new DrawingScrollViewer { Content = new RenderSampleAntDropdowns { Margin = new Thickness(24) } };
            f.Paint(); f.Bitmap.Save(Path.Combine(output, $"split-{theme}.png"));
        }
        using var perf = new InputRasterFixture(); perf.Scene.AnimationsEnabled = false;
        var page = new RenderSampleColorPickers { Margin = new Thickness(24) }; perf.Scene.Content = new DrawingScrollViewer { Content = page }; perf.Paint();
        var watch = Stopwatch.StartNew(); page.BoundPicker.IsDropDownOpen = true; perf.Paint(); watch.Stop();
        Console.WriteLine($"ColorPicker actual Gallery first open+paint @1100x1400,125%: {watch.Elapsed.TotalMilliseconds:F2} ms");
        var start = GC.GetAllocatedBytesForCurrentThread(); watch.Restart();
        for (var i = 0; i < 48; i++) { page.Model.Color = MediaColor.FromHsv(i * 7, .7, .9); perf.Pointer(page.BoundPicker, PointerPhase.Moved); perf.Paint(); }
        watch.Stop(); Console.WriteLine($"ColorPicker MVVM+pointer+layout+paint: {watch.Elapsed.TotalMilliseconds / 48:F2} ms/frame, {(GC.GetAllocatedBytesForCurrentThread() - start) / 48} B/frame");
    }
}
