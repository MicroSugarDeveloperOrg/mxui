using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TextDecorationLocation.Baseline: a line through the baseline the glyphs stand on, above an underline.</summary>
[TestClass]
public sealed class TextDecorationBaselineTests
{
    private const int Width = 300, Height = 80;

    private static int LineRowInGap(TextDecorationKind decorations, out int glyphBottom)
    {
        using var scene = new DrawingScene();
        var text = new DrawingTextBlock { Text = "M          M", FontSize = 40, Foreground = new SolidColorBrush(Colors.Black), TextDecorations = decorations,
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        scene.Content = text; scene.OnLoaded();
        var pixels = scene.RenderToImage(TestSnapshots.Create(), new DrawingSnapshotOptions(new Size(Width, Height))).CopyRgba32Pixels();
        bool Ink(int x, int y) => pixels[(y * Width + x) * 4 + 3] > 128;
        glyphBottom = -1;
        for (var y = 0; y < Height; y++) for (var x = 0; x < 20; x++) if (Ink(x, y)) glyphBottom = Math.Max(glyphBottom, y);
        // A column in the spaces between the two M's carries only the decoration.
        var column = 90;
        for (var y = 0; y < Height; y++) if (Ink(column, y)) return y;
        return -1;
    }

    [TestMethod]
    public void BaselineLineSitsOnTheGlyphBottomsAboveTheUnderline()
    {
        var baseline = LineRowInGap(TextDecorationKind.Baseline, out var glyphBottom);
        var underline = LineRowInGap(TextDecorationKind.Underline, out _);
        Assert.IsTrue(baseline > 0 && underline > 0, "Both decorations draw through the spaces.");
        Assert.AreEqual(glyphBottom, baseline, 2, "The baseline line meets the bottom of an M.");
        Assert.IsTrue(underline > baseline, $"The underline is below the baseline ({underline} vs {baseline}).");
    }
}
