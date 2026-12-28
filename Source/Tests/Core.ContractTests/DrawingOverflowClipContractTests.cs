using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>
/// Avalonia semantics. An element arranged smaller than its content does not clip
/// it: the overflow is drawn and hit-tested, as in Avalonia, which has no WPF layout clip (<c>GetLayoutClip</c>).
/// Only <c>ClipToBounds</c> clips. Ported WPF views set it where they relied on the layout clip.
/// </summary>
[TestClass]
public sealed class DrawingOverflowClipContractTests
{
    private const int Width = 320, Height = 80;

    private static DrawingRectangle Red(double width) => new() { Width = width, Height = 60, Fill = Brushes.Red };

    private static bool IsRed(byte[] pixels, int x, int y)
    {
        var i = (y * Width + x) * 4;
        return pixels[i + 3] > 200 && pixels[i] > 200 && pixels[i + 1] < 60 && pixels[i + 2] < 60;
    }

    // A title bar at 1024 wide: a horizontal row in a star column narrower than its items.
    private static (DrawingScene Scene, DrawingStack Row, DrawingRectangle[] Items) Mount(bool clipToBounds)
    {
        var items = new[] { Red(100), Red(100), Red(100) };
        var row = new DrawingStack { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = clipToBounds };
        foreach (var item in items) row.Children.Add(item);
        var grid = new DrawingGrid { Width = 300, Height = 60, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star(1d) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.Children.Add(row);
        var scene = new DrawingScene { Content = grid };
        scene.OnLoaded();
        return (scene, row, items);
    }

    private static byte[] Render(DrawingScene scene) =>
        scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(Width, Height))).CopyRgba32Pixels();

    [TestMethod]
    public void OverflowPastTheSlotIsDrawnAndHitWithoutClipToBounds()
    {
        var (scene, row, items) = Mount(clipToBounds: false);
        using var _ = scene;
        var pixels = Render(scene);
        Assert.AreEqual(150d, row.LayoutRect.Width, "the row is arranged in the 150 star column");
        Assert.IsTrue(IsRed(pixels, 175, 30), "the second item draws past the column edge");
        Assert.IsTrue(IsRed(pixels, 250, 30), "the third item draws over the next column");
        Assert.AreSame(items[2], scene.HitTest(new Point(250, 30)), "the overflow is hittable");
    }

    [TestMethod]
    public void ClipToBoundsCutsTheOverflowAtTheSlotForPaintAndHitTest()
    {
        var (scene, row, items) = Mount(clipToBounds: true);
        using var _ = scene;
        var pixels = Render(scene);
        Assert.AreEqual(150d, row.LayoutRect.Width);
        Assert.IsTrue(IsRed(pixels, 140, 30), "the part inside the column is drawn");
        Assert.IsFalse(IsRed(pixels, 175, 30), "cut at the column edge");
        Assert.IsFalse(IsRed(pixels, 250, 30));
        Assert.AreSame(items[1], scene.HitTest(new Point(140, 30)));
        Assert.AreNotSame(items[2], scene.HitTest(new Point(250, 30)), "clipped overflow is not hittable");
    }
}
