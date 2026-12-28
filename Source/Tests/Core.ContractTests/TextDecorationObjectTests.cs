using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TextDecoration objects (stroke, thickness / offset units, dashes) on text blocks.</summary>
[TestClass]
public sealed class TextDecorationObjectTests
{
    private static readonly Color Red = Color.FromRgb(255, 0, 0);

    // Rows (top..bottom) holding pure red pixels, and the red pixel count on the first such row.
    private static (List<int> Rows, int FirstRowCount) RedRows(TextDecoration decoration, double fontSize = 28)
    {
        var block = new DrawingTextBlock { Text = "MMMMMMMM", Theme = null, Foreground = new SolidColorBrush(Colors.Black),
            TextStyle = new MicroSugar.Mxui.Typography.FontDescriptor("Arial", fontSize),
            TextDecorationStyles = new TextDecorationCollection { decoration } };
        block.Measure(300, 100); block.Arrange(new Rect(0, 0, 300, 100));
        var pixels = TestSnapshots.Capture(300, 100, ctx => block.Draw(ctx)).CopyRgba32Pixels();
        var rows = new List<int>(); var first = 0;
        for (var y = 0; y < 100; y++)
        {
            var count = 0;
            for (var x = 0; x < 300; x++) { var i = (y * 300 + x) * 4; if (pixels[i] > 200 && pixels[i + 1] < 40 && pixels[i + 2] < 40 && pixels[i + 3] > 200) count++; }
            if (count > 0) { if (rows.Count == 0) first = count; rows.Add(y); }
        }
        return (rows, first);
    }

    [TestMethod]
    public void ThicknessUnitsResolveAgainstTheFont()
    {
        var pixel = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 3, StrokeThicknessUnit = TextDecorationUnit.Pixel });
        Assert.AreEqual(3, pixel.Rows.Count, "3 pixels thick.");
        var recommended = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2 });
        Assert.AreEqual(2 * TextDecoration.RecommendedThickness(28), recommended.Rows.Count, "Multiples of the recommended thickness.");
        var em = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 0.25, StrokeThicknessUnit = TextDecorationUnit.FontRenderingEmSize });
        Assert.AreEqual(7, em.Rows.Count, "A quarter of the 28 px font size.");
    }

    [TestMethod]
    public void OffsetsMoveTheLineAndLocationsDiffer()
    {
        var plain = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThicknessUnit = TextDecorationUnit.Pixel });
        var lowered = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThicknessUnit = TextDecorationUnit.Pixel,
            StrokeOffset = 4, StrokeOffsetUnit = TextDecorationUnit.Pixel });
        Assert.AreEqual(plain.Rows[0] + 4, lowered.Rows[0], "A positive offset moves the line down.");
        var over = RedRows(new TextDecoration { Location = TextDecorationKind.Overline, Stroke = new SolidColorBrush(Red), StrokeThicknessUnit = TextDecorationUnit.Pixel });
        Assert.IsTrue(over.Rows[0] < plain.Rows[0] - 10, "The overline sits above the underline.");
    }

    [TestMethod]
    public void SquareCapsExtendTheLine()
    {
        var flat = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 4, StrokeThicknessUnit = TextDecorationUnit.Pixel });
        var square = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 4, StrokeThicknessUnit = TextDecorationUnit.Pixel,
            StrokeLineCap = DrawingLineCap.Square });
        // Half the thickness at each end; the text starts at the block's left edge, so the left half is clipped.
        // The text ends within a pixel, which one of the lines can cover enough to be counted.
        Assert.AreEqual(flat.FirstRowCount + 2, square.FirstRowCount, 1d);
    }

    [TestMethod]
    public void DashesLeaveGaps()
    {
        var solid = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2, StrokeThicknessUnit = TextDecorationUnit.Pixel });
        var dashed = RedRows(new TextDecoration { Stroke = new SolidColorBrush(Red), StrokeThickness = 2, StrokeThicknessUnit = TextDecorationUnit.Pixel,
            StrokeDashArray = new DoubleCollection(new[] { 2d, 2d }) });
        Assert.IsTrue(dashed.FirstRowCount < solid.FirstRowCount * 0.7 && dashed.FirstRowCount > solid.FirstRowCount * 0.3,
            $"Dashes cover about half the line ({dashed.FirstRowCount} of {solid.FirstRowCount}).");
    }

    [TestMethod]
    public void ChangingADecorationInvalidatesTheTextBlockWithoutHoldingIt()
    {
        var decoration = new TextDecoration();
        var collection = new TextDecorationCollection { decoration };
        var block = new DrawingTextBlock { Text = "x", TextDecorationStyles = collection };
        var invalidated = 0; block.Invalidated += (_, _) => invalidated++;
        decoration.StrokeThickness = 3;
        Assert.IsTrue(invalidated > 0, "Editing a decoration redraws the text.");
        Assert.AreEqual(TextDecorationKind.Underline, decoration.Location);
        decoration.Location = TextDecorationKind.Underline | TextDecorationKind.Overline; // not a single location: rejected
        Assert.AreEqual(TextDecorationKind.Underline, decoration.Location);

        WeakReference Detached()
        {
            var transient = new DrawingTextBlock { Text = "y", TextDecorationStyles = collection };
            return new WeakReference(transient);
        }
        var weak = Detached();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.IsFalse(weak.IsAlive, "A shared collection does not keep its text blocks alive.");
    }
}

[TestClass]
public sealed class TextDecorationObjectXamlTests
{
    [TestMethod]
    public void TextDecorationObjectsCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingTextBlock xmlns="urn:mxui:drawing" Text="x">
              <DrawingTextBlock.TextDecorationStyles>
                <TextDecoration Location="Strikethrough" Stroke="#FF0000" StrokeThickness="2" StrokeThicknessUnit="Pixel" StrokeOffset="1" StrokeDashArray="2 1" StrokeLineCap="Round" />
                <TextDecoration Stroke="Red" />
              </DrawingTextBlock.TextDecorationStyles>
            </DrawingTextBlock>
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "TextDecorationUnit.Pixel");
        StringAssert.Contains(result.Generated, "TextDecorationKind.Strikethrough");
    }
}
