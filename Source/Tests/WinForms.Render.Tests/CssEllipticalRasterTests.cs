using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void EllipticalPercentageRadiiReachFillBorderAndShadowPixels(bool skia)
    {
        using var frame = new InputRasterFixture(skia); frame.Scene.Background = Brushes.White;
        var target = new DrawingBorder { Width = 200, Height = 80, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = Brushes.Blue, BorderBrush = Brushes.Red, BorderThickness = 4, ClipToBounds = false,
            BoxShadow = new DrawingBoxShadowCollection(new DrawingBoxShadow(240, 0, 0, color: Color.FromRgb(0, 255, 0))) };
        BindableValueSubscription.ApplyLocal(target, DrawingElement.CornerRadiusProperty, new DrawingCssBoxValue(true,
            new(.4, true), new(.4, true), new(.4, true), new(.4, true), new(.25, true), new(.25, true), new(.25, true), new(.25, true)));
        frame.Scene.Content = target; frame.Paint(); frame.Paint();
        Assert.AreEqual(80d, target.CornerRadius.TopLeft); Assert.AreEqual(20d, target.CornerRadius.TopLeftY);
        var bounds = SwitchWaveSceneRect(target);
        var border = BoxPixel(frame.Bitmap, bounds.Left + 10, bounds.Top + 12);
        Assert.IsTrue(border.R > 180 && border.B < 80, "Ellipse border must follow the filled curve: " + border);
        var shadow = BoxPixel(frame.Bitmap, bounds.Left + 250, bounds.Top + 12);
        Assert.IsTrue(shadow.G > 180 && shadow.R < 60 && shadow.B < 60, "Shadow must use elliptical radii: " + shadow);
        var corner = BoxPixel(frame.Bitmap, bounds.Left + 2, bounds.Top + 2);
        Assert.IsTrue(corner.R > 245 && corner.G > 245 && corner.B > 245, "Outside the ellipse must remain clear.");
        var center = BoxPixel(frame.Bitmap, bounds.Left + 100, bounds.Top + 40); Assert.IsTrue(center.B > 240 && center.R < 15);
        var artifact = Path.Combine(Path.GetTempPath(), "mxui-ellipse-" + (skia ? "skia" : "gdi") + ".png");
        frame.Bitmap.Save(artifact); Console.WriteLine("Ellipse raster: " + artifact);
    }
}
