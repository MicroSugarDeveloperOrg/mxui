using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.WinForms;
using Color = MicroSugar.Mxui.Media.Color;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void CssGradientAlphaInterpolationReachesRealRasterPixels(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.Background = Brushes.White;
        using var border = new DrawingBorder { Width = 400, Height = 120, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(24) };
        var first = Color.FromArgb(12, 0, 255, 20); var second = Color.FromArgb(240, 255, 0, 180);
        MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal(border, DrawingElement.BackgroundProperty,
            DrawingCssPaint.Linear(90, 0, 0, new(first), new(second)));
        f.Scene.Content = border; f.Paint(); var bounds = SwitchWaveSceneRect(border);
        foreach (var amount in new[] { .1, .25, .5, .75, .9 })
        {
            var expected = Color.Mix(first, second, 1 - amount, amount);
            var actual = BoxPixel(f.Bitmap, bounds.Left + bounds.Width * amount, bounds.Top + bounds.Height / 2);
            int OnWhite(byte component) => (int)Math.Round(component * expected.A / 255d + 255 - expected.A);
            Assert.IsTrue(Math.Abs(actual.R - OnWhite(expected.R)) <= 4 && Math.Abs(actual.G - OnWhite(expected.G)) <= 4 && Math.Abs(actual.B - OnWhite(expected.B)) <= 4,
                $"{(skia ? "Skia" : "GDI")} CSS alpha at {amount}: {actual}; expected {OnWhite(expected.R)},{OnWhite(expected.G)},{OnWhite(expected.B)}");
        }
        MicroSugar.Mxui.Data.BindableValueSubscription.ApplyLocal(border, DrawingElement.BackgroundProperty,
            DrawingCssPaint.Linear(90, 0, 0, new(Colors.Red, new(.5, true)), new(Colors.Blue, new(.5, true))));
        f.Paint();
        var left = BoxPixel(f.Bitmap, bounds.Left + bounds.Width * .49, bounds.Top + bounds.Height / 2);
        var right = BoxPixel(f.Bitmap, bounds.Left + bounds.Width * .51, bounds.Top + bounds.Height / 2);
        Assert.IsTrue(left.R > 250 && left.B < 5 && right.B > 250 && right.R < 5, $"CSS hard stop was lost: {left} / {right}");
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryCssPaintAndIndexedBindingPagesUseOrdinaryNavigationAndInput(bool skia)
    {
        var saved = MxuiApplication.SharedApplication;
        try
        {
            var app = new GallerySampleApp(); ApplicationBuilder.UseMxuiApp(() => app).Use(() => new ApplicationLifeCycle()).Build();
            using var f = new InputRasterFixture(skia); f.Scene.Resources.MergedDictionaries.Add(app.Resources);
            using var css = GalleryAppearance.Create().AttachScope(f.Scene);
            var model = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(model); f.Scene.Content = shell; f.Paint();
            model.SelectedKey = GalleryPageKeys.CssColors; f.Paint(); var page = (CssColorPage)shell.PageHost.Children.Single();
            var colorModel = (CssColorPageViewModel)model.CurrentPage!;
            Assert.IsInstanceOfType<LinearGradientBrush>(page.BrushGradientText.Foreground);
            Assert.AreSame(colorModel.ImageInk,page.BrushImageText.Foreground);
            Assert.IsInstanceOfType<DrawingLayoutBrush>(page.BrushTiledText.Foreground);
            Assert.IsInstanceOfType<LinearGradientBrush>(page.BrushGradientBorder.BorderBrush);
            Assert.IsTrue(page.BackgroundListMotion.StyleClasses.Contains("css-background-list-motion"));
            Assert.IsTrue(page.BackgroundListTransition.StyleClasses.Contains("css-background-list-transition"));
            Assert.IsTrue(page.BackgroundListDiscrete.StyleClasses.Contains("css-background-list-discrete"));
            Assert.IsTrue(page.ClosureSize.LayoutRect.Width is >=160 and <=560);
            Assert.IsTrue(page.ClosureAxes.StyleClasses.Contains("css-axis-closure"));
            Assert.IsTrue(page.ClosureColor.StyleClasses.Contains("css-color-motion-closure"));
            Assert.IsTrue(page.ClosureDiscrete.StyleClasses.Contains("css-discrete-closure"));
            Assert.IsInstanceOfType<LinearGradientBrush>(page.AngleGradient.Background); Assert.IsInstanceOfType<RadialGradientBrush>(page.RadialGradient.Background);
            Assert.IsInstanceOfType<DrawingSampledGradientBrush>(page.RepeatingGradient.Background);
            Assert.IsInstanceOfType<DrawingSampledGradientBrush>(page.ConicGradient.Background);
            Assert.IsInstanceOfType<DrawingSampledGradientBrush>(page.HintGradient.Background);
            Assert.IsInstanceOfType<DrawingLayeredBrush>(page.LayeredGradient.Background);
            var oldLength = page.RelativeLengthGradient.Width;
            colorModel.LengthFontSize = 18; f.Paint();
            Assert.AreEqual(oldLength + 48, page.RelativeLengthGradient.Width, .01);
            Assert.IsInstanceOfType<DrawingLayeredBrush>(page.ConstraintGradient.Background);
            Assert.AreEqual(colorModel.PreviewWidth * .7 - 18, page.ConstraintGradient.LayoutRect.Width, .01,
                $"length={page.ConstraintGradient.WidthLength}; absolute={page.ConstraintGradient.Width}; desired={page.ConstraintGradient.DesiredSize}; font={page.ConstraintGradient.FontSize}; parent={page.ConstraintGradient.VisualParent?.LayoutRect}");
            Assert.AreEqual(108d, page.ConstraintGradient.LayoutRect.Height, .01);
            Assert.AreEqual(new Thickness(14, 9), page.ConstraintGradient.Padding);
            var before = (LinearGradientBrush)page.MixedGradient.Background!;
            page.ColorEditor.Focus(); page.ColorEditor.Selection = new(0, page.ColorEditor.Text.Length);
            ProfileGalleryWork((skia ? "Skia" : "GDI") + " css-color-input", () => { f.Scene.OnTextInput(new("#ff0000")); f.Paint(); });
            Assert.AreEqual("#ff0000", colorModel.Colors.Text); Assert.AreNotEqual(before, page.MixedGradient.Background);
            var original = page.AngleGradient.Background;
            var templates = 0; using (RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "Template.Create") templates++; }))
                ProfileGalleryWork((skia ? "Skia" : "GDI") + " gradient-resize", () => { colorModel.PreviewWidth = 580; f.Paint(); });
            Assert.AreEqual(0, templates); Assert.AreNotEqual(original, page.AngleGradient.Background);
            Assert.AreEqual(580, page.AngleGradient.LayoutRect.Width, .01);
            Assert.AreEqual(580 * .7 - 18, page.ConstraintGradient.LayoutRect.Width, .01);
            Save("css-paints");
            model.SearchText = "集合索引"; f.Paint();
            f.Click(SelectWalk(shell).OfType<DrawingMenuItem>().Single(item => Equals(item.Key, GalleryPageKeys.BindingPaths))); f.Paint();
            var bindingPage = (BindingPathsPage)shell.PageHost.Children.Single(); var bindingModel = (BindingPathsPageViewModel)model.CurrentPage!;
            bindingPage.FirstPerson.Focus(); bindingPage.FirstPerson.Selection = new(0, bindingPage.FirstPerson.Text.Length);
            f.Scene.OnTextInput(new("真实输入")); f.Paint(); Assert.AreEqual("真实输入", bindingModel.People[0].Name); Assert.AreEqual("真实输入", bindingPage.FirstPersonEcho.Text);
            ProfileGalleryWork((skia ? "Skia" : "GDI") + " indexed-insert", () => { bindingModel.Insert.Execute(null); f.Paint(); });
            Assert.AreEqual(bindingModel.People[0].Name, bindingPage.FirstPerson.Text);
            f.Click(bindingPage.BusySwitch); f.Paint(); Assert.IsTrue(bindingModel.IsBusy); Assert.IsFalse(bindingPage.ReadyButton.IsEnabled);
            Save("binding-paths");
            void Save(string name)
            {
                var folder = Environment.GetEnvironmentVariable("MXUI_CSS_BINDING_ARTIFACTS");
                if (!string.IsNullOrEmpty(folder)) { Directory.CreateDirectory(folder); f.Bitmap.Save(Path.Combine(folder, name + (skia ? "-skia.png" : "-gdi.png"))); }
            }
        }
        finally { MxuiApplication.SharedApplication = saved; }
    }
}
