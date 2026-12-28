using MicroSugar.Mxui.Data;
using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;
using Color = MicroSugar.Mxui.Media.Color;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void LayeredCssPaintCompositesFrontToBackWithRoundedClipping(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.Background = Brushes.White;
        var target = new DrawingBorder { Width = 200, Height = 100, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new(16) };
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty, DrawingCssPaint.Layers(
            DrawingCssPaint.Linear(90, 0, 0, new(Color.FromArgb(128, 255, 0, 0)), new(Color.FromArgb(128, 255, 0, 0))), DrawingCssPaint.Solid(Colors.Blue)));
        f.Scene.Content = target; f.Paint();
        var box = SwitchWaveSceneRect(target);
        var center = BoxPixel(f.Bitmap, box.Left + box.Width / 2, box.Top + box.Height / 2);
        Assert.IsTrue(Math.Abs(center.R - 128) <= 2 && center.G < 2 && Math.Abs(center.B - 127) <= 2, center.ToString());
        var corner = BoxPixel(f.Bitmap, box.Left, box.Top);
        Assert.IsTrue(corner.R > 250 && corner.G > 250 && corner.B > 250, corner.ToString());
        // An opaque front layer must hide all lower layers; this catches reversed CSS order.
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty, DrawingCssPaint.Layers(DrawingCssPaint.Solid(Colors.Red), DrawingCssPaint.Solid(Colors.Blue)));
        f.Paint(); center = BoxPixel(f.Bitmap, box.Left + box.Width / 2, box.Top + box.Height / 2);
        Assert.IsTrue(center.R > 250 && center.B < 2, center.ToString());
    }

    [TestMethod]
    [DataRow(SecondEngine.On)]
    public void AdvancedCssGradientsReachPhysicalPixelsAndReuseTheirRaster(bool skia)
    {
        using var f = new InputRasterFixture(skia); f.Scene.Background = Brushes.White;
        var target = new DrawingBorder { Width = 400, Height = 160, Margin = new Thickness(24), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new(12) };
        var paint = DrawingCssPaint.Linear(90, 0, 0, new(Colors.Red, new(0)), new(Colors.Red, new(10)), new(Colors.Blue, new(10)), new(Colors.Blue, new(20))).WithOptions(true, ColorInterpolationSpace.Srgb);
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty, paint); f.Scene.Content = target;
        var rasters = 0; using var observer = RenderPerformanceDiagnostics.Subscribe(sample => { if (sample.Stage == "CSS.Gradient.Rasterize") rasters++; });
        f.Paint(); var box = SwitchWaveSceneRect(target);
        var red = BoxPixel(f.Bitmap, box.Left + 5, box.Top + 60); var blue = BoxPixel(f.Bitmap, box.Left + 15, box.Top + 60);
        Assert.IsTrue(red.R > 250 && red.B < 5 && blue.B > 250 && blue.R < 5, $"{red} / {blue}");
        f.Paint(); Assert.AreEqual(1, rasters, "Unchanged paint must not rerasterize each frame.");
        target.Width = 420; f.Paint(); Assert.AreEqual(2, rasters);
        var conic = DrawingCssPaint.Conic(0, new(.5, true), new(.5, true), new(Colors.Red, new(0, true)), new(Colors.Red, new(.25, true)),
            new(Colors.Green, new(.25, true)), new(Colors.Green, new(.5, true)), new(Colors.Blue, new(.5, true)), new(Colors.Blue, new(.75, true)), new(Colors.White, new(.75, true)), new(Colors.White, new(1, true)));
        BindableValueSubscription.ApplyLocal(target, DrawingElement.BackgroundProperty, conic); f.Paint(); box = SwitchWaveSceneRect(target);
        var first = BoxPixel(f.Bitmap, box.Left + box.Width / 2 + 30, box.Top + box.Height / 2 - 30);
        var third = BoxPixel(f.Bitmap, box.Left + box.Width / 2 - 30, box.Top + box.Height / 2 + 30);
        Assert.IsTrue(first.R > 250 && first.B < 5 && third.B > 250 && third.R < 5);
        var corner = BoxPixel(f.Bitmap, box.Left, box.Top); Assert.IsTrue(corner.R > 250 && corner.G > 250 && corner.B > 250, "Rounded clipping must survive sampled brush dispatch.");
        var folder = Environment.GetEnvironmentVariable("MXUI_CSS_GRADIENT_ARTIFACTS");
        if (!string.IsNullOrEmpty(folder)) { Directory.CreateDirectory(folder); f.Bitmap.Save(Path.Combine(folder, "advanced-gradient-" + (skia ? "skia" : "gdi") + ".png")); }
    }
}
