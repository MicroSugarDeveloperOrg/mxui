using System.Diagnostics;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Input;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.RenderSample;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryCssColorsIsDiscoverableAndOpensFromTheMainWindow(bool skia)
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture(skia);
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var css = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel(); var shell = new GalleryShell(); shell.Attach(vm);
        f.Scene.Content = shell; f.Paint();
        var overview = (OverviewPageViewModel)vm.CurrentPage!;
        var component = overview.Groups.SelectMany(group => group.Items).Single(item => item.Key == GalleryPageKeys.CssColors);
        Assert.IsTrue(component.IsImplemented);
        Assert.IsTrue(SelectWalk(shell.PageHost).OfType<DrawingTextBlock>().Any(text => text.Text == component.Title), "The overview must contain the CSS color card.");
        var search = SelectWalk(shell).OfType<DrawingTextBox>().Single(box => box.StyleClasses.Contains("header-search"));
        f.Click(search); f.Scene.OnTextInput(new TextInputEventArgs("CSS 颜色")); f.Paint();
        Assert.AreEqual("CSS 颜色", vm.SearchText);
        var item = SelectWalk(shell).OfType<DrawingMenuItem>().Single(node => Equals(node.Key, GalleryPageKeys.CssColors));
        var watch = Stopwatch.StartNew(); f.Click(item); f.Paint();
        Console.WriteLine($"Gallery CSS colors menu + paint ({(skia ? "Skia" : "GDI")}): {watch.Elapsed.TotalMilliseconds:F2}ms");
        Assert.AreEqual(GalleryPageKeys.CssColors, vm.SelectedKey);
        Assert.IsInstanceOfType<CssColorPageViewModel>(vm.CurrentPage);
        var page = shell.PageHost.Children.OfType<CssColorPage>().Single();
        var swatches = SelectWalk(page).OfType<DrawingBorder>().Where(border => border.StyleClasses.Contains("css-color-swatch")).ToArray();
        foreach (var required in new[] { "css-color-hsl", "css-color-hwb", "css-color-lab", "css-color-ok", "css-color-p3", "css-color-alpha", "css-mix-srgb", "css-mix-linear", "css-mix-oklab", "css-mix-shorter", "css-mix-longer" })
            Assert.IsTrue(swatches.Any(border => border.StyleClasses.Contains(required)), "Missing color swatch: " + required);
        f.Click(page.ColorEditor); page.ColorEditor.Selection = new(0, page.ColorEditor.Text.Length);
        Assert.IsTrue(page.ColorEditor.IsFocused);
        f.Scene.OnTextInput(new TextInputEventArgs("hsl(120 100% 50%)")); f.Paint();
        Assert.AreEqual("hsl(120 100% 50%)", page.ColorEditor.Text);
        Assert.AreEqual("hsl(120 100% 50%)", ((CssColorPageViewModel)vm.CurrentPage!).Colors.Text);
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)page.LiveColor.Background!).Color);
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)page.LiveColor.BorderBrush!).Color);
        var bounds = SwitchWaveSceneRect(page.LiveColor);
        var pixel = BoxPixel(f.Bitmap, bounds.Left + 18, bounds.Bottom - 10);
        Assert.IsTrue(pixel.G > 240 && pixel.R < 10 && pixel.B < 10, $"Gallery used color must reach the raster backend: {pixel}");
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void CssColorSampleUsesNormalInputAndPaintsCurrentColorOnBothBackends(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        var before = GC.GetAllocatedBytesForCurrentThread(); var watch = Stopwatch.StartNew();
        var page = new RenderSampleStyleCompatibility(); f.Scene.Content = page; f.Paint();
        Console.WriteLine($"CSS colors first frame: {watch.Elapsed.TotalMilliseconds:F2}ms, {(GC.GetAllocatedBytesForCurrentThread() - before) / 1048576d:F2}MiB");
        var swatches = SelectWalk(page).OfType<DrawingBorder>().Where(border => border.StyleClasses.Contains("css-color-swatch")).ToArray();
        Assert.AreEqual(7, swatches.Length);
        Assert.IsTrue(swatches.All(border => border.Background is SolidColorBrush));
        Assert.AreEqual(6, swatches.Count(border => !ReferenceEquals(border, page.CssLiveColor)));
        var editor = page.CssColorEditor;
        f.Click(editor); editor.Selection = new(0, editor.Text.Length);
        watch.Restart(); f.Scene.OnTextInput(new TextInputEventArgs("hsl(120 100% 50%)")); f.Paint();
        Console.WriteLine($"CSS colors input + paint: {watch.Elapsed.TotalMilliseconds:F2}ms");
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)page.CssLiveColor.Background!).Color);
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)page.CssLiveColor.BorderBrush!).Color);
        var bounds = SwitchWaveSceneRect(page.CssLiveColor);
        var pixel = BoxPixel(f.Bitmap, bounds.Left + 18, bounds.Bottom - 10);
        Assert.IsTrue(pixel.G > 240 && pixel.R < 10 && pixel.B < 10, $"The used color must reach the raster backend: {pixel}");
        editor.Selection = new(0, editor.Text.Length); f.Scene.OnTextInput(new TextInputEventArgs("rgb(invalid)")); f.Paint();
        Assert.AreEqual(Colors.Lime, ((SolidColorBrush)page.CssLiveColor.Background!).Color);
        StringAssert.Contains(page.CssColorStatus.Text, "无效");
        editor.Text = "color(display-p3 .445 .529 .891)"; f.Paint();
        Assert.AreEqual(Color.ParseCss(editor.Text), ((SolidColorBrush)page.CssLiveColor.Background!).Color);
        f.Scene.Content = null; f.Scene.Content = page; f.Paint();
        editor.Text = "rebeccapurple"; f.Paint();
        Assert.AreEqual(Color.ParseCss("rebeccapurple"), ((SolidColorBrush)page.CssLiveColor.BorderBrush!).Color);
    }
}
