using MicroSugar.Mxui.DrawControls;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;

namespace MicroSugar.Mxui.ContractTests;

/// <summary>Standard TextOptions (TextRenderingMode, TextHintingMode, BaselinePixelAlignment).</summary>
[TestClass]
public sealed class TextOptionsTests
{
    private static int PartialAlpha(DrawingImage image)
    {
        var pixels = image.CopyRgba32Pixels(); var count = 0;
        for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] is > 0 and < 255) count++;
        return count;
    }

    private static (int Partial, int Ink) DrawText(DrawingTextOptions options)
    {
        var image = TestSnapshots.Capture(160, 40, context =>
        {
            using var layout = ((ITextLayoutContext)context).CreateTextLayout(new TextLayoutRequest("Mxui text 123", null, null, TextLayoutWrapping.NoWrap));
            using (context.Save())
            {
                ((ITextOptionsDrawingContext)context).SetTextOptions(options);
                ((ITextLayoutContext)context).DrawTextLayout(layout, new Point(4, 4), Colors.Black);
            }
        });
        var pixels = image.CopyRgba32Pixels(); var ink = 0;
        for (var i = 3; i < pixels.Length; i += 4) if (pixels[i] > 0) ink++;
        return (PartialAlpha(image), ink);
    }

    [TestMethod]
    public void AliasTextHasNoPartialCoverageAndDefaultIsAntialiased()
    {
        var smooth = DrawText(default);
        var alias = DrawText(new DrawingTextOptions(TextRenderingMode.Alias, TextHintingMode.Unspecified, BaselinePixelAlignment.Unspecified));
        Assert.IsTrue(smooth.Partial > 0, "Default text is antialiased.");
        Assert.IsTrue(alias.Ink > 0, "Aliased text still draws.");
        Assert.AreEqual(0, alias.Partial, "Alias draws bilevel glyphs.");
        var again = DrawText(default);
        Assert.AreEqual(smooth, again, "Default options rebuild the original glyph run.");
    }

    [TestMethod]
    public void InvalidOptionsAreRejected()
    {
        TestSnapshots.Capture(10, 10, context =>
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ((ITextOptionsDrawingContext)context)
                .SetTextOptions(new DrawingTextOptions((TextRenderingMode)9, TextHintingMode.None, BaselinePixelAlignment.Aligned)));
        });
    }

    [TestMethod]
    public void InheritedTextOptionsReachDescendantText()
    {
        DrawingImage Draw(TextRenderingMode mode)
        {
            using var scene = new DrawingScene(null); using var panel = new DrawingPanel();
            using var text = new DrawingTextBlock { Text = "Mxui text 123", Theme = null, Foreground = new SolidColorBrush(Colors.Black) };
            DrawingRenderOptions.SetTextRenderingMode(panel, mode);
            scene.Children.Add(panel); panel.Children.Add(text); scene.Arrange(new Rect(0, 0, 160, 40));
            panel.Arrange(new Rect(0, 0, 160, 40)); text.Measure(160, 40); text.Arrange(new Rect(2, 2, 156, 36));
            return TestSnapshots.Capture(160, 40, context =>
            {
                scene.DrawToContext(context, new Size(160, 40), arrangeRoots: false);
            });
        }
        Assert.IsTrue(PartialAlpha(Draw(TextRenderingMode.Unspecified)) > 0);
        Assert.AreEqual(0, PartialAlpha(Draw(TextRenderingMode.Alias)), "The ancestor's TextRenderingMode reaches the text.");
        Assert.AreEqual(TextHintingMode.Unspecified, DrawingRenderOptions.GetTextHintingMode(new DrawingPanel()));
    }

    [TestMethod]
    public void TextOptionsCompileFromXaml()
    {
        var result = TemplatePartAliasContractTests.Compile("""
            <DrawingStack xmlns="urn:mxui:drawing" DrawingRenderOptions.TextRenderingMode="Alias" DrawingRenderOptions.TextHintingMode="Strong"
                          DrawingRenderOptions.BaselinePixelAlignment="Unaligned" />
            """);
        Assert.AreEqual(0, result.Code, result.Errors);
        StringAssert.Contains(result.Generated, "TextRenderingMode.Alias");
    }
}
