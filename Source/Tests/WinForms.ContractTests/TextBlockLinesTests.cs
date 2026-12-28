using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.ExceptionServices;
using MicroSugar.Mxui;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms;
using Point = System.Drawing.Point;
using Size = System.Drawing.Size;

namespace WinForms.ContractTests;

/// <summary>The native text block wraps, limits and trims lines, and measures exactly what it paints.</summary>
[TestClass, DoNotParallelize]
public sealed class TextBlockLinesTests
{
    private const string Paragraph = "A long paragraph wraps across several lines. All words should be visible. Final word END.";

    [TestMethod]
    public void MeasuredHeightHoldsEveryPaintedLineAtEveryWidth() => RunOnStaThread(() =>
    {
        var measurer = new TextMeasurer();
        using var label = new TextLabel { Text = Paragraph, Wrapping = TextLayoutWrapping.Wrap, BackColor = Color.White, ForeColor = Color.Black };
        label.Font = System.Windows.Forms.Control.DefaultFont;
        var scale = label.DeviceDpi / 96d;
        for (var width = 60; width <= 400; width += 7)
        {
            var size = measurer.Measure(Request(Paragraph, width, TextLayoutWrapping.Wrap));
            var pixels = new Size((int)Math.Round(width * scale), (int)Math.Round(size.Height * scale));
            // Extra room must not reveal ink below the measured height, and the measured height must keep all of it.
            Assert.AreEqual(Ink(label, new(pixels.Width, pixels.Height + 200)), Ink(label, pixels), $"width={width}");
            Assert.IsTrue(size.Width <= width + 1, $"width={width}, measured={size.Width}");
        }
    });

    [TestMethod]
    public void LineLimitsWrappingAndLineBreaksDecideTheHeight() => RunOnStaThread(() =>
    {
        var measurer = new TextMeasurer();
        double Height(string text, double width, TextLayoutWrapping wrapping, int? lines = null) => measurer.Measure(Request(text, width, wrapping, lines)).Height;
        var line = Height("One", 130, TextLayoutWrapping.NoWrap);

        Assert.AreEqual(line, Height(Paragraph, 130, TextLayoutWrapping.NoWrap), .01, "Without wrapping the text stays on one line.");
        Assert.IsTrue(Height(Paragraph, 130, TextLayoutWrapping.Wrap) >= 4 * line);
        Assert.AreEqual(line, Height(Paragraph, double.PositiveInfinity, TextLayoutWrapping.Wrap), .01);
        Assert.AreEqual(2 * line, Height(Paragraph, 130, TextLayoutWrapping.Wrap, 2), 2);
        Assert.AreEqual(line, Height("One", 130, TextLayoutWrapping.Wrap, 2), .01, "The limit is not a minimum.");
        Assert.AreEqual(2 * line, Height("One\r\nTwo", 130, TextLayoutWrapping.NoWrap), 2);
        Assert.IsTrue(Height("Incomprehensibilities", 60, TextLayoutWrapping.Wrap) > line, "A word that does not fit breaks between characters.");
        Assert.IsTrue(measurer.Measure(Request("A & B", 200, TextLayoutWrapping.NoWrap)).Width > measurer.Measure(Request("A  B", 200, TextLayoutWrapping.NoWrap)).Width, "An ampersand is text.");
    });

    [TestMethod]
    public void PaintingHonoursNoWrapLineLimitAndAlignment() => RunOnStaThread(() =>
    {
        using var label = new TextLabel { Text = Paragraph, BackColor = Color.White, ForeColor = Color.Black };
        var line = System.Windows.Forms.TextRenderer.MeasureText("0", label.Font).Height;
        var tall = new Size(140, line * 10);
        Assert.IsTrue(LastInkRow(label, tall) < line, "NoWrap paints one line even in a tall label.");
        label.Wrapping = TextLayoutWrapping.Wrap;
        Assert.IsTrue(LastInkRow(label, tall) > line * 3, "The paragraph needs four lines at this width.");
        label.MaxLines = 2;
        Assert.IsTrue(LastInkRow(label, tall) is var last && last > line && last < line * 2, $"last={LastInkRow(label, tall)}, line={line}");
        label.Trimming = TextLayoutTrimming.WordEllipsis;
        Assert.IsTrue(LastInkRow(label, tall) < line * 2);
        label.MaxLines = null; label.Trimming = TextLayoutTrimming.None; label.Text = "One"; label.TextAlign = ContentAlignment.MiddleCenter;
        Assert.IsTrue(LastInkRow(label, tall) > line * 4, "Centered text stays vertically centered.");
    });

    [TestMethod]
    public void TrimmingEndsInAnEllipsisAtTheRequestedBoundary() => RunOnStaThread(() =>
    {
        var font = System.Windows.Forms.Control.DefaultFont;
        int Width(string text) => TextLabel.Measure(text, font, int.MaxValue, TextLayoutWrapping.NoWrap, null).Width;
        var line = TextLabel.Measure("0", font, int.MaxValue, TextLayoutWrapping.NoWrap, null).Height;
        foreach (var wrapping in new[] { TextLayoutWrapping.NoWrap, TextLayoutWrapping.Wrap })
            for (var width = 100; width <= 220; width += 11)
            {
                var area = new Size(width, wrapping == TextLayoutWrapping.Wrap ? line * 2 : line);
                var word = TextLabel.Trim(Paragraph, font, area, wrapping, TextLayoutTrimming.WordEllipsis);
                var character = TextLabel.Trim(Paragraph, font, area, wrapping, TextLayoutTrimming.CharacterEllipsis);
                foreach (var trimmed in new[] { word, character })
                {
                    var size = TextLabel.Measure(trimmed, font, width, wrapping, null);
                    Assert.IsTrue(trimmed.EndsWith('…') && size.Width <= width && size.Height <= area.Height, $"{wrapping} {width}: {trimmed}");
                    Assert.IsTrue(Paragraph.StartsWith(trimmed[..^1], StringComparison.Ordinal), trimmed);
                }
                Assert.AreEqual(' ', Paragraph[word.Length - 1], $"{wrapping} {width}: {word}");
                Assert.IsTrue(character.Length >= word.Length, $"{word} / {character}");
            }

        string Single(string text, int width, TextLayoutTrimming trimming, int lines = 1)
            => TextLabel.Trim(text, font, new Size(width, line * lines), TextLayoutWrapping.NoWrap, trimming);
        Assert.AreEqual("One two", Single("One two", Width("One two"), TextLayoutTrimming.WordEllipsis), "Text that fits stays whole.");
        Assert.AreEqual("…", Single("Incomprehensibilities", 40, TextLayoutTrimming.WordEllipsis), "No whole word fits.");
        Assert.AreEqual("One…", Single("One\r\nTwo", 200, TextLayoutTrimming.WordEllipsis), "Hidden lines leave an ellipsis.");
        Assert.AreEqual("One…\nTwo", Single("One Incomprehensibilities\nTwo", Width("One Incompre"), TextLayoutTrimming.WordEllipsis, 2), "Each line trims by itself.");
    });

    [TestMethod]
    public void TextBlockPropertiesReachTheNativeLabel() => RunOnStaThread(() =>
    {
        ApplicationBuilder.UseMxuiApp<TestApplication>().Use(() => new ApplicationLifeCycle())
            .UseViewHandler(() => new ViewHandlerProvider()).UseDispatcher<MxuiDispatcher>().Build();
        using var block = new MicroSugar.Mxui.TextBlock { Text = Paragraph, Wrapping = TextLayoutWrapping.Wrap };
        var label = (TextLabel)block.Handler!.PlatformView!.View!;
        Assert.AreEqual(TextLayoutWrapping.Wrap, label.Wrapping);
        block.MaxLines = 3; block.Trimming = TextLayoutTrimming.CharacterEllipsis; block.Wrapping = TextLayoutWrapping.NoWrap;
        Assert.AreEqual(3, label.MaxLines); Assert.AreEqual(TextLayoutTrimming.CharacterEllipsis, label.Trimming); Assert.AreEqual(TextLayoutWrapping.NoWrap, label.Wrapping);
    });

    private static TextLayoutRequest Request(string text, double width, TextLayoutWrapping wrapping, int? lines = null)
        => new(text, FontDescriptor.Default, new MicroSugar.Mxui.Size(width, double.PositiveInfinity), wrapping, maxLines: lines);

    private static int Ink(TextLabel label, Size size)
    {
        var count = 0; Scan(label, size, _ => count++); return count;
    }
    private static int LastInkRow(TextLabel label, Size size)
    {
        var last = -1; Scan(label, size, row => last = Math.Max(last, row)); return last;
    }
    private static void Scan(TextLabel label, Size size, Action<int> ink)
    {
        label.Size = size;
        using var image = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        label.DrawToBitmap(image, new Rectangle(Point.Empty, size));
        for (var y = 0; y < size.Height; y++)
            for (var x = 0; x < size.Width; x++)
                if (image.GetPixel(x, y).GetBrightness() < .6f) ink(y);
    }

    private static void RunOnStaThread(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    private sealed class TestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
