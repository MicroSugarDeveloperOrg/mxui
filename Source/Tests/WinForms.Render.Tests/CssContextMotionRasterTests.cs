using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.GallerySample;
using MicroSugar.Mxui.GallerySample.Navigation;
using MicroSugar.Mxui.GallerySample.ViewModels;
using MicroSugar.Mxui.GallerySample.ViewModels.Pages;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void RelativeTransformAndShadowsReachBothRasterBackends(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        f.Scene.Background = Brushes.White;
        using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
        var box = new DrawingBorder { Width = 100, Height = 56, FontSize = 20, ClipToBounds = false,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(30) };
        box.StyleClasses.Add("css-relative-transform-shadow"); f.Scene.Content = box; f.Paint();
        Assert.AreEqual(45, box.RenderTransform.OffsetX, 1e-7);
        Assert.AreEqual(5, box.RenderTransform.OffsetY, 1e-7);
        var bounds = SwitchWaveSceneRect(box);
        var center = BoxPixel(f.Bitmap, bounds.Left + 95, bounds.Top + 33);
        Assert.IsTrue(Math.Abs(center.R - 22) <= 2 && Math.Abs(center.G - 119) <= 2 && Math.Abs(center.B - 255) <= 2, $"Translated fill: {center}");
        var outside = BoxPixel(f.Bitmap, bounds.Left + 10, bounds.Top + 28);
        Assert.IsTrue(outside.R > 250 && outside.G > 250 && outside.B > 250, $"Original position must be empty: {outside}");
        var shadow = BoxPixel(f.Bitmap, bounds.Left + 148, bounds.Top + 40);
        Assert.IsTrue(shadow.R < 254 && shadow.R > 150 && Math.Abs(shadow.R - shadow.G) < 3, $"Relative blur must reach pixels outside the fill: {shadow}");
        box.FontSize = 30; f.Paint(); Assert.AreEqual(55, box.RenderTransform.OffsetX, 1e-7);
        Assert.AreEqual(14, box.BoxShadow[0].BlurRadius, 1e-7);
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void GalleryRelativeLengthExamplesBindAnimateAndWithdrawNormally(bool skia)
    {
        var app = new GallerySampleApp(); using var f = new InputRasterFixture(skia);
        f.Scene.IsReducedMotionPreferred = false;
        f.Scene.Resources.MergedDictionaries.Add(app.Resources);
        using var appearance = GalleryAppearance.Create().AttachScope(f.Scene);
        var vm = new GalleryWindowViewModel { SelectedKey = GalleryPageKeys.CssColors };
        var shell = new GalleryShell(); shell.Attach(vm); f.Scene.Content = shell; f.Paint();
        var page = shell.PageHost.Children.OfType<CssColorPage>().Single();
        var model = (CssColorPageViewModel)vm.CurrentPage!;
        var box = page.RelativeTransformShadow; var moving = page.RelativeLengthMotion;
        Assert.AreEqual(37.5 + model.LengthFontSize, box.RenderTransform.OffsetX, 1e-7);
        f.Paint(TimeSpan.FromMilliseconds(750)); var position = moving.RenderTransform.OffsetX;
        Assert.IsTrue(position > model.LengthFontSize * .25);
        model.LengthFontSize = 30; model.PreviewWidth = 600; f.Paint(TimeSpan.Zero);
        Assert.AreEqual(30, box.FontSize); Assert.AreEqual(67.5, box.RenderTransform.OffsetX, 1e-7);
        Assert.IsTrue(moving.RenderTransform.OffsetX > position, "An unchanged animation phase must resolve the new font and containing width.");
        f.Scene.AnimationsEnabled = false; f.Paint();
        Assert.AreNotEqual(ValueSource.Animation, moving.GetValueSource(DrawingElement.RenderTransformProperty));
        vm.SelectedKey = GalleryPageKeys.Button; f.Paint();
        Assert.AreEqual(DrawingTransform.Identity, box.RenderTransform);
        Assert.AreEqual(0, box.BoxShadow.Count);
        Assert.AreNotEqual(ValueSource.Animation, moving.GetValueSource(DrawingElement.RenderTransformProperty));
    }
}
