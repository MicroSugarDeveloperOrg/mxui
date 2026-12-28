using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.Media;
using MicroSugar.Mxui.Rendering;
#if MXUI_TEST_GTK4
using DrawingSession = MicroSugar.Mxui.GTK4.Rendering.Gtk4DrawingSession;
#else
using DrawingSession = MicroSugar.Mxui.GTK.Rendering.GtkDrawingSession;
#endif

namespace MicroSugar.Mxui.ContractTests;
#if !MXUI_TEST_GTK4

using Cairo = MicroSugar.Mxui.GTK.Native.Cairo.Drawing;
#endif

[TestClass]
public class GtkHanFallbackTests
{
#if MXUI_TEST_GTK4
    [ClassInitialize]
    public static void Initialize(TestContext _) => Cairo.Module.Initialize();
#endif

    [TestMethod]
    public void UntaggedHanMatchesSimplifiedChineseFallback()
    {
        var differences = new List<char>();
        foreach (var glyph in "文字后端与")
        {
            var actual = Render(glyph.ToString(), null);
            var simplified = Render(glyph.ToString(), "zh-CN");
            var japanese = Render(glyph.ToString(), "ja-JP");
            var english = Render(glyph.ToString(), "en-US");
            Console.WriteLine($"{glyph} default={Hash(actual)} zh={Hash(simplified)} ja={Hash(japanese)} en={Hash(english)}");
            if (!actual.SequenceEqual(simplified)) differences.Add(glyph);
        }

        Assert.AreEqual(0, differences.Count, string.Join(", ", differences));

    }

    [TestMethod]
    public void CommonCharactersKeepTheDefaultLanguage()
    {
        var locale = System.Globalization.CultureInfo.CurrentCulture.Name;
        if (string.IsNullOrEmpty(locale)) locale = "en-US";
        foreach (var text in new[] { "0123456789", "12.50%", "12:34", "€", ".", "User 123" })
            CollectionAssert.AreEqual(Render(text, locale), Render(text, null), text);
    }

    [TestMethod]
    public void LatinDigitsAndHanShareTheSameLine()
    {
        // Latin supplies the script of the digits. Changing language for the
        // Han run must not disturb the preceding run or its baseline.
        foreach (var text in new[] { "A123文字", "é12:34后", "A𠀀与B9" })
            CollectionAssert.AreEqual(Render(text, "zh-CN"), Render(text, null), text);
    }

    private static string Hash(byte[] pixels) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels));

    private static byte[] Render(string glyph, string? language)
    {
        using var target = new Cairo.ImageSurface(Cairo.Format.Argb32, 320, 64);
        using var native = new Cairo.Context(target);
        using var session = new DrawingSession(native,
            new RenderSurfaceInfo(new Size(320, 64), 320, 64, 1, 1, 5), () => { });
        var context = (ITextLayoutContext)session.Context;
        using var layout = context.CreateTextLayout(new TextLayoutRequest(glyph,
            new FontDescriptor(fontSize: 32), new Size(320, 64), language: language));
        context.DrawTextLayout(layout, Point.Zero, Colors.White);
        target.Flush();
        var pixels = new byte[320 * 64];
#if MXUI_TEST_GTK4
        var data = target.GetData();
#else
        var data = target.Data.AsSpan();
#endif
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 320; x++)
                pixels[y * 320 + x] = (byte)(BitConverter.ToInt32(data.Slice(y * target.Stride + x * 4, 4)) >> 24);
        Assert.IsTrue(pixels.Any(alpha => alpha != 0));
        return pixels;
    }
}
