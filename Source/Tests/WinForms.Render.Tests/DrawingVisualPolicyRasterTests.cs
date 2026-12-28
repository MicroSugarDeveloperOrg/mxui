using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
using Brushes = MicroSugar.Mxui.Media.Brushes;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

public partial class AntDesignInputTests
{
    [TestMethod, DataRow(SecondEngine.On)]
    public void SceneVisualGatesRemoveAndRestoreRoundedInkAndShadowPixels(bool skia)
    {
        using var f = new InputRasterFixture(skia);
        var box = new DrawingBorder { Theme = null, Width = 120, Height = 80, Margin = new Thickness(40),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(16), Background = Brushes.Lime, ClipToBounds = false,
            Effects = new DrawingEffectChain(new DrawingOpacityEffect(.7)),
            BoxShadow = new(new DrawingBoxShadow(20, 0, 0, color: Colors.Blue)) };
        f.Scene.Content = box; f.Paint();
        var bounds = SwitchWaveSceneRect(box);
        var corner = BoxPixel(f.Bitmap, bounds.Left + 1, bounds.Top + 1);
        var shadow = BoxPixel(f.Bitmap, bounds.Right + 8, bounds.Top + 40);
        f.Scene.RoundedCornersEnabled = false; f.Paint();
        var square = BoxPixel(f.Bitmap, bounds.Left + 1, bounds.Top + 1);
        Assert.AreNotEqual(corner.ToArgb(), square.ToArgb(), "The used contour changes immediately.");
        f.Scene.EffectsEnabled = false; f.Paint();
        Assert.AreNotEqual(shadow.ToArgb(), BoxPixel(f.Bitmap, bounds.Right + 8, bounds.Top + 40).ToArgb(),
            "Disabling effects must remove already painted outward shadow ink.");
        Assert.AreEqual(new CornerRadius(16), box.GetValue(DrawingElement.CornerRadiusProperty));
        Assert.AreEqual(1, box.GetValue(DrawingElement.EffectsProperty).Count);
        Assert.AreEqual(1, box.GetValue(DrawingBorder.BoxShadowProperty).Count);
        f.Scene.RoundedCornersEnabled = true; f.Scene.EffectsEnabled = true; f.Paint();
        Assert.AreEqual(corner.ToArgb(), BoxPixel(f.Bitmap, bounds.Left + 1, bounds.Top + 1).ToArgb());
        Assert.AreEqual(shadow.ToArgb(), BoxPixel(f.Bitmap, bounds.Right + 8, bounds.Top + 40).ToArgb());
    }
}
