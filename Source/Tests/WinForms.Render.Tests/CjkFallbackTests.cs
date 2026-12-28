using System.Drawing;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Rendering.Gdi;
using MicroSugar.Mxui.Typography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;

namespace MicroSugar.Mxui.ContractTests;

[TestClass, DoNotParallelize]
public class CjkFallbackTests
{
    [TestMethod]
    [DataRow(null, "软件共用几何文字由当前后端测量与绘制", "Microsoft YaHei UI")]
    [DataRow("zh-CN", "软件共用几何文字由当前后端测量与绘制", "Microsoft YaHei UI")]
    [DataRow("zh-Hant", "軟體測量與繪製", "Microsoft JhengHei UI")]
    [DataRow("ja", "ソフトウェアの文字測定", "Yu Gothic UI")]
    [DataRow("ko", "소프트웨어문자측정", "Malgun Gothic")]
    public void LanguageSelectsTheExpectedGlyphAdvances(string? language, string text, string expected)
    {
        using var bitmap = new Bitmap(600, 80);
        using var graphics = Graphics.FromImage(bitmap);
        using var face = new Font(expected, 16, GraphicsUnit.Pixel);
        if (!string.Equals(expected, face.Name, StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive($"Install {expected} to run this font contract.");
        var owner = new object();
        using var explicitFace = WinFormsDrawingSession.CreateLayout(graphics, new(text, new FontDescriptor(expected, 16), language: language), owner, 1);
        using var automatic = WinFormsDrawingSession.CreateLayout(graphics, new(text, new FontDescriptor("Segoe UI", 16), language: language), owner, 1);
        CollectionAssert.AreEqual(new[] { expected }, automatic.RunFontNames(0));
        Assert.IsEmpty(explicitFace.RunFontNames(0));
        Assert.AreEqual(explicitFace.Metrics.Lines.Single().Width, automatic.Metrics.Lines.Single().Width, 0.01);
        for (int i = 1; i < text.Length; i++)
            Assert.AreEqual(explicitFace.GetCaretBounds(graphics, owner, 1, i).X,
                automatic.GetCaretBounds(graphics, owner, 1, i).X, 0.02, $"Caret at {i}");
    }

    [TestMethod]
    public void SharedParagraphReflowMatchesFreshDirectionAndCaretGeometry()
    {
        const string mixed = "软件 \u2067אב\u2069 Preview";
        using var bitmap = new Bitmap(320, 200);
        using var graphics = Graphics.FromImage(bitmap);
        var owner = new object();
        foreach (var text in new[] { mixed, mixed + "\r\n\r\n软字\n" })
        {
            foreach (var direction in new[] { TextLayoutDirection.LeftToRight, TextLayoutDirection.RightToLeft, TextLayoutDirection.Auto })
            {
                foreach (var width in new[] { 70, 160 })
                {
                    var style = new FontDescriptor("Segoe UI", 16);
                    TextLayoutRequest Request(bool shared) => new(text, style, new(width, 200),
                        wrapping: TextLayoutWrapping.Wrap, direction: direction) { PreferSharedMeasurements = shared };
                    using var actual = WinFormsDrawingSession.CreateLayout(graphics, Request(true), owner, 1);
                    using var fresh = WinFormsDrawingSession.CreateLayout(graphics, Request(false), owner, 1);
                    CollectionAssert.AreEqual(fresh.RenderedLines.ToArray(), actual.RenderedLines.ToArray());
                    CollectionAssert.AreEqual(fresh.ResolvedRightToLeft.ToArray(), actual.ResolvedRightToLeft.ToArray());
                    CollectionAssert.AreEqual(fresh.Metrics.Lines.ToArray(), actual.Metrics.Lines.ToArray());
                    for (var offset = 0; offset <= text.Length; offset++)
                    {
                        if (offset > 0 && offset < text.Length && text[offset - 1] == '\r' && text[offset] == '\n')
                        {
                            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => fresh.GetCaretBounds(graphics, owner, 1, offset));
                            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => actual.GetCaretBounds(graphics, owner, 1, offset));
                        }
                        else
                        {
                            Assert.AreEqual(fresh.GetCaretBounds(graphics, owner, 1, offset), actual.GetCaretBounds(graphics, owner, 1, offset));
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void MixedGraphemesKeepTheirCaretEdgesWhenCachedAndDrawn()
    {
        const string text = "Mxui 软件 Preview";
        using var bitmap = new Bitmap(400, 80);
        using var graphics = Graphics.FromImage(bitmap);
        var owner = new object();
        var request = new TextLayoutRequest(text, new FontDescriptor("Segoe UI", 16), lineHeight: 28) { PreferSharedMeasurements = true };
        using var measured = WinFormsDrawingSession.CreateLayout(graphics, request, owner, 1);
        using var cached = WinFormsDrawingSession.CreateLayout(graphics, request, owner, 1);
        CollectionAssert.AreEqual(new[] { "Segoe UI", "Microsoft YaHei UI", "Segoe UI" }, cached.RunFontNames(0));
        Assert.AreEqual(28d, cached.Metrics.Lines.Single().Height);
        cached.Draw(graphics, owner, 1, 0, 0, Color.Black);
        for (int i = 0; i <= text.Length; i++)
        {
            var caret = cached.GetCaretBounds(graphics, owner, 1, i);
            Assert.AreEqual(measured.GetCaretBounds(graphics, owner, 1, i), caret);
            Assert.AreEqual(i, cached.HitTestTextPosition(graphics, owner, 1, new Point(caret.X, 12)));
        }
    }

    [TestMethod]
    public void MixedGlyphInkAlignsWithTheBaselinesOfItsIndividualFaces()
    {
        using var face = new Font("Microsoft YaHei UI", 16, GraphicsUnit.Pixel);
        if (!string.Equals(face.Name, "Microsoft YaHei UI", StringComparison.OrdinalIgnoreCase))
            Assert.Inconclusive("Install Microsoft YaHei UI for the mixed baseline contract.");
        const int scale = 4;
        const int margin = 8;
        using var actual = new Bitmap(320, 192);
        using var expected = new Bitmap(actual.Width, actual.Height);
        using var paint = Graphics.FromImage(actual);
        using var reference = Graphics.FromImage(expected);
        paint.ScaleTransform(scale, scale);
        reference.ScaleTransform(scale, scale);
        var owner = new object();
        TextLayoutRequest Request(string text, string family) =>
            new(text, new FontDescriptor(family, 16), lineHeight: 32, language: "zh-CN");
        using var mixed = WinFormsDrawingSession.CreateLayout(paint, Request("M软", "Segoe UI"), owner, 1);
        var baseline = mixed.Metrics.Lines.Single().Baseline;
        var boundary = mixed.GetCaretBounds(paint, owner, 1, 1).X;
        mixed.Draw(paint, owner, 1, margin, margin, Color.Black);
        DrawReference("M", "Segoe UI", 0);
        DrawReference("软", "Microsoft YaHei UI", boundary);

        // Align two independent single-face layouts on the declared baseline.
        // At 4x resolution the half-DIP tolerance is two physical pixels.
        var split = (int)Math.Round((margin + boundary) * scale);
        double latin = InkCenter(actual, 0, split) - InkCenter(expected, 0, split);
        double han = InkCenter(actual, split, actual.Width) - InkCenter(expected, split, actual.Width);
        Assert.AreEqual(0d, latin / scale, 0.5);
        Assert.AreEqual(0d, han / scale, 0.5);
        Assert.AreEqual(latin / scale, han / scale, 0.5);

        void DrawReference(string text, string family, double left)
        {
            using var layout = WinFormsDrawingSession.CreateLayout(reference, Request(text, family), owner, 1);
            layout.Draw(reference, owner, 1, margin + (float)left,
                margin + (float)(baseline - layout.Metrics.Lines.Single().Baseline), Color.Black);
        }

        static double InkCenter(Bitmap image, int left, int right)
        {
            long total = 0, weighted = 0;
            for (int x = left; x < right; x++)
                for (int y = 0; y < image.Height; y++)
                {
                    int alpha = image.GetPixel(x, y).A;
                    total += alpha;
                    weighted += alpha * y;
                }
            Assert.IsGreaterThan(0L, total);
            return (double)weighted / total;
        }
    }


    [TestMethod]
    public void CoveredLatinRemainsOnTheOriginalPath()
    {
        using var bitmap = new Bitmap(400, 80);
        using var graphics = Graphics.FromImage(bitmap);
        var owner = new object();
        var descriptor = new FontDescriptor("Segoe UI", 16);
        using var baseline = WinFormsDrawingSession.CreateLayout(graphics, new("Mxui Preview 3", descriptor), owner, 1);
        using var tagged = WinFormsDrawingSession.CreateLayout(graphics, new("Mxui Preview 3", descriptor, language: "zh-CN"), owner, 1);
        Assert.IsEmpty(tagged.RunFontNames(0));
        CollectionAssert.AreEqual(baseline.Metrics.Lines.ToArray(), tagged.Metrics.Lines.ToArray());
        for (int i = 0; i < 120; i++)
            Assert.AreEqual(baseline.HitTestTextPosition(graphics, owner, 1, new Point(i, 8)),
                tagged.HitTestTextPosition(graphics, owner, 1, new Point(i, 8)));
    }

    [TestMethod]
    public void ApplicationFallbackPrecedesLanguageMappingAndInvalidatesCachedLines()
    {
        var previous = MxuiApplication.SharedApplication;
        try
        {
            using var bitmap = new Bitmap(400, 80);
            using var graphics = Graphics.FromImage(bitmap);
            var owner = new object();
            var request = new TextLayoutRequest("文字", new FontDescriptor("Segoe UI", 16), language: "zh-CN") { PreferSharedMeasurements = true };
            foreach (var expected in new[] { "Yu Gothic UI", "Microsoft JhengHei UI" })
            {
                ApplicationBuilder.UseMxuiApp<FontTestApplication>().Use(() => new ApplicationLifeCycle())
                    .UseFonts(options => options.Fallbacks = [new FontFallback(Typography.FontFamily.Installed(expected))]).Build();
                using var layout = WinFormsDrawingSession.CreateLayout(graphics, request, owner, 1);
                CollectionAssert.AreEqual(new[] { expected }, layout.RunFontNames(0));
            }
        }
        finally { MxuiApplication.SharedApplication = previous; }
    }
    private sealed class FontTestApplication : MxuiApplication
    {
        protected override Task<IVirtualView?> OnCreating() => Task.FromResult<IVirtualView?>(null);
        protected override Task<bool> OnStarting() => Task.FromResult(true);
        protected override Task<bool> OnStopping() => Task.FromResult(true);
        protected override Task<bool> OnStopped() => Task.FromResult(true);
    }
}
