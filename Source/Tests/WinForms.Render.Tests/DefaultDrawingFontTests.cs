using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using MicroSugar.Mxui.Rendering;
using MicroSugar.Mxui.Typography;
using MicroSugar.Mxui.WinForms;
using MicroSugar.Mxui.WinForms.Rendering;
using Family = MicroSugar.Mxui.Typography.FontFamily;

namespace MicroSugar.Mxui.WinForms.Render.Tests;

[TestClass]
public sealed class DefaultDrawingFontTests
{
    [TestMethod]
    public void SystemDrawingRequestUsesTheWinFormsUiFamilyAtTheRequestedPixelSize()
    {
        using var font = WinFormsFonts.Create(FontDescriptor.ForFamily(Family.System, 18));
        Assert.AreEqual(System.Windows.Forms.Control.DefaultFont.FontFamily.Name, font.FontFamily.Name);
        Assert.AreEqual(18f, font.Size);
        Assert.AreEqual(GraphicsUnit.Pixel, font.Unit);
    }

    [TestMethod, DataRow(1.25), DataRow(1.5), DataRow(2.0)]
    public void ScaledDpiTextMatchesEquivalentDevicePixelText(double scale)
    {
        using var fromDips = Render(scale, 18);
        using var fromPixels = Render(1, 18 * scale);
        var ink = 0;
        var start = (int)(69 * scale);
        for (var y = start; y < start + (int)Math.Ceiling(18 * scale) + 7; y++)
        for (var x = start; x < start + (int)Math.Ceiling(18 * scale * 1.25); x++)
        {
            var expected = fromPixels.GetPixel(x, y);
            var actual = fromDips.GetPixel(x, y);
            Assert.AreEqual(expected.ToArgb(), actual.ToArgb(), $"Text pixel at ({x}, {y}) at {scale:P0}.");
            if (actual.R > 144) ink++;
        }
        Assert.IsGreaterThan(0, ink, "The compared region must contain visible text.");

        Bitmap Render(double geometryScale, double fontSize)
        {
            const int side = 192;
            var bitmap = new Bitmap(side, side, PixelFormat.Format32bppPArgb);
            try
            {
                using var graphics = Graphics.FromImage(bitmap);
                graphics.Clear(Color.Black);
                var size = new MicroSugar.Mxui.Size(side / geometryScale, side / geometryScale);
                using var session = new WinFormsDrawingSession(graphics,
                    new RenderSurfaceInfo(size, side, side, geometryScale, 1), () => { });
                using var opacity = session.PushOpacity(.85);
                session.Context.FillRectangle(new Rect(0, 0, size.Width, size.Height), MicroSugar.Mxui.Media.Colors.DarkGray);
                var offset = 69 * scale / geometryScale;
                session.Context.ConcatTransform(DrawingTransform.Translation(offset, offset));
                var context = (ITextLayoutContext)session.Context;
                var request = new TextLayoutRequest("Aa 中文 · DPI round trip", FontDescriptor.ForFamily(Family.System, fontSize),
                    new MicroSugar.Mxui.Size(72 / geometryScale, 50 / geometryScale), lineHeight: 42 / geometryScale);
                using var text = context.CreateTextLayout(request);
                context.DrawTextLayout(text, new MicroSugar.Mxui.Point(0, 0), MicroSugar.Mxui.Media.Colors.White);
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }
    }

    [TestMethod]
    public void SoftwareTextHasGrayscaleCoverageOnATransparentTarget()
    {
        using var bitmap = new Bitmap(160, 48, PixelFormat.Format32bppPArgb);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Transparent);
        using (var session = new WinFormsDrawingSession(graphics,
            new RenderSurfaceInfo(new MicroSugar.Mxui.Size(160, 48), 160, 48, 1, 1), () => { }))
        {
            Assert.AreEqual(TextRenderingHint.AntiAliasGridFit, graphics.TextRenderingHint);
            ((ITextDrawingContext)session).DrawText("Aa 中文", new MicroSugar.Mxui.Point(2, 2),
                MicroSugar.Mxui.Media.Colors.White, FontDescriptor.ForFamily(Family.System, 18));
        }
        var partialCoverage = 0;
        for (var y = 0; y < bitmap.Height; y++)
            for (var x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).A is > 0 and < 255) partialCoverage++;
        Assert.IsGreaterThan(0, partialCoverage, "Text edges must contain grayscale alpha coverage rather than only binary pixels.");
    }
}
